using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RimTalk.Data;
using RimTalk.Service;
using RimWorld;
using Verse;

namespace RimTalkAINaming;

public enum NameMode
{
    /// <summary>A newborn: first name and nickname are chosen, the family name is kept.</summary>
    Baby,
    /// <summary>Not a newborn, but the first name is editable (e.g. dev mode): first name and nickname, family name kept.</summary>
    Full,
    /// <summary>Only the nickname is editable (vanilla adults).</summary>
    Nickname
}

public static class NamingService
{
    public const int MaxFirstLength = 12;
    public const int MaxNickLength = 16;
    public const string MemoryEventKey = "KLR_NamedChild";

    public static bool CanName(Pawn baby)
    {
        return baby != null && !baby.Dead && baby.Name != null
               && baby.babyNamingDeadline >= Find.TickManager.TicksGame
               && baby.Faction != null && baby.Faction.IsPlayer;
    }

    /// <summary>Starts an AI request. Must be called on the main thread; the returned task completes on a worker thread.</summary>
    public static Task<BabyNameData> RequestNames(Pawn baby, int count, string extraRequest, IEnumerable<string> alreadySuggested)
        => RequestNames(baby, NameMode.Baby, count, extraRequest, alreadySuggested);

    public static Task<BabyNameData> RequestNames(Pawn pawn, NameMode mode, int count, string extraRequest, IEnumerable<string> alreadySuggested)
    {
        try
        {
            var request = new TalkRequest(mode == NameMode.Baby
                ? BuildInstruction(pawn, count, extraRequest, alreadySuggested)
                : BuildNicknameInstruction(pawn, mode == NameMode.Full, count, extraRequest, alreadySuggested), pawn)
            {
                Context = mode == NameMode.Baby ? BuildContext(pawn) : BuildNicknameContext(pawn, mode == NameMode.Full)
            };
            return AIService.Query<BabyNameData>(request);
        }
        catch (Exception e)
        {
            Log.Error($"[RimTalk AI Naming] Failed to start the request: {e}");
            return Task.FromResult<BabyNameData>(null);
        }
    }

    public static List<BabyNameCandidate> Clean(BabyNameData data)
    {
        var result = new List<BabyNameCandidate>();
        if (data?.Names == null) return result;
        foreach (var c in data.Names)
        {
            if (c == null) continue;
            string first = Trim(c.First, MaxFirstLength);
            string nick = Trim(c.Nick, MaxNickLength);
            if (first.NullOrEmpty()) first = Trim(nick, MaxFirstLength);
            if (first.NullOrEmpty()) continue;
            if (nick.NullOrEmpty()) nick = first;
            string latin = c.Latin?.Replace("\n", " ").Trim();
            result.Add(new BabyNameCandidate { First = first, Nick = nick, Latin = latin, Meaning = FixPunctuation(c.Meaning?.Trim() ?? "") });
        }
        return result;
    }

    /// <summary>Full name for display. The placeholder name of a newborn has the family name as its short name, which reads like the mother.</summary>
    public static string FullName(Pawn p) => p == null ? null : (p.Name?.ToStringFull ?? p.LabelShort);

    /// <summary>In Japanese, use the half-width punctuation the game's own Japanese text uses. Names are left as they are.</summary>
    private static string FixPunctuation(string s)
    {
        if (s.NullOrEmpty()) return s;
        string folder = LanguageDatabase.activeLanguage?.folderName;
        if (folder == null || !folder.StartsWith("Japanese")) return s;
        return s.Replace("、", ", ").Replace("。", ". ").Replace("？", "?").Replace("！", "!").Trim();
    }

    /// <summary>Names the game itself would give this baby, as style examples. Main thread only; the RNG state is restored.</summary>
    private static List<string> ExampleNames(Pawn baby, bool nicknames = false)
    {
        var result = new List<string>();
        Rand.PushState();
        try
        {
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    var name = PawnBioAndNameGenerator.GeneratePawnName(baby, NameStyle.Full, null, false, baby.genes?.Xenotype);
                    string s = name is NameTriple nt ? (nicknames ? nt.Nick : nt.First) : name is NameSingle ns ? ns.Name : name?.ToStringShort;
                    if (!s.NullOrEmpty() && !result.Contains(s)) result.Add(s);
                }
                catch
                {
                    // examples are optional
                }
            }
        }
        finally
        {
            Rand.PopState();
        }
        return result;
    }

    private static string Trim(string s, int max)
    {
        if (s == null) return null;
        s = s.Replace("\n", " ").Replace("\"", "").Trim();
        return s.Length > max ? s.Substring(0, max) : s;
    }

    private static string BuildInstruction(Pawn baby, int count, string extraRequest, IEnumerable<string> alreadySuggested)
    {
        var sb = new StringBuilder();
        string lang = Constant.Lang;
        bool single = baby.Name is NameSingle;
        sb.AppendLine($"The colony has a newborn baby. Suggest {count} name candidate(s) for the baby.");
        sb.AppendLine("Think about the parents, their culture and beliefs, the colony and the situation of the birth, and give each name a short story behind it.");
        if (single)
            sb.AppendLine("This person uses a single name only. Put the name in 'first' and the same value in 'nick'.");
        else
            sb.AppendLine("Only the first name and the nickname are chosen. The family name is kept, so do not include it.");
        sb.AppendLine($"'first' must be at most {MaxFirstLength} characters and 'nick' at most {MaxNickLength} characters. The nickname may be the same as the first name.");
        // Default style. Asking for names "written in <language>" made the AI give native names (e.g. two-kanji Japanese names)
        // that stand out from the game's own name lists.
        sb.AppendLine("Names must fit the world of RimWorld: a frontier planet in the far future, with people of many cultures. By default, keep the feel of the game's own name lists (see the examples in the context).");
        sb.AppendLine("If the parents' culture, ideoligion or xenotype has a distinct flavor, the names may lean toward it.");
        AppendScriptRules(sb, lang, "the request for this baby, or the parents' culture");
        sb.AppendLine($"Write 'meaning' in {lang}: the origin or wish behind the name, in 1-2 short sentences.");
        sb.AppendLine("Avoid names already used by people in the colony.");

        string style = AINamingMod.Settings.NamingStyle;
        if (!style.NullOrEmpty()) sb.AppendLine($"Naming style requested by the player (takes priority over the default style above): {style}");
        if (!extraRequest.NullOrEmpty()) sb.AppendLine($"Additional request for this baby (takes priority over the default style above): {extraRequest}");

        var avoid = alreadySuggested?.Where(n => !n.NullOrEmpty()).Distinct().ToList();
        if (avoid != null && avoid.Count > 0)
            sb.AppendLine($"These were already suggested, so suggest different names: {string.Join(", ", avoid)}");

        sb.AppendLine(JsonForm);
        return sb.ToString();
    }

    private const string JsonForm = "Must return JSON only, in this form: {\"names\":[{\"latin\":\"...\",\"first\":\"...\",\"nick\":\"...\",\"meaning\":\"...\"}]}";

    /// <summary>
    /// Asking for names "in Japanese" gave Japanese names and words (e.g. katakana of Japanese words), which stand out
    /// from the game's name lists. So the name is first made up in Latin letters, then transliterated.
    /// </summary>
    private static void AppendScriptRules(StringBuilder sb, string lang, string whoCanAskForNative)
    {
        sb.AppendLine("First make up each name in Latin letters, as a name of this world, in the feel of the example names (the examples may be transliterated into the game's language), and put it in 'latin'.");
        sb.AppendLine($"Then write that same name in the script of {lang} and put it in 'first' / 'nick' (transliterate the sound; if {lang} uses Latin letters, keep it as it is).");
        sb.AppendLine($"Do not use names or words of {lang}'s own culture, unless the player's naming style, {whoCanAskForNative} clearly asks for them.");
    }

    private static string BuildContext(Pawn baby)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Baby]");
        sb.AppendLine($"Gender: {baby.gender.GetLabel()}");
        if (baby.genes?.Xenotype != null) sb.AppendLine($"Xenotype: {baby.genes.XenotypeLabel}");
        if (baby.Name is NameTriple t && !t.Last.NullOrEmpty()) sb.AppendLine($"Family name: {t.Last}");

        AppendParent(sb, "Mother", baby.GetMother());
        AppendParent(sb, "Father", baby.GetFather());

        var siblings = baby.relations?.RelatedPawns?
            .Where(p => p != baby && p.RaceProps.Humanlike && PawnRelationDefOf.Sibling.Worker.InRelation(baby, p))
            .Select(p => p.LabelShort).ToList();
        if (siblings != null && siblings.Count > 0) sb.AppendLine($"Siblings: {string.Join(", ", siblings)}");

        sb.AppendLine();
        sb.AppendLine("[Colony]");
        var faction = Faction.OfPlayer;
        if (faction != null) sb.AppendLine($"Colony name: {faction.Name}");
        var ideo = Faction.OfPlayer?.ideos?.PrimaryIdeo;
        if (ideo != null) AppendIdeo(sb, "Main ideoligion", ideo);
        var map = baby.MapHeld;
        if (map != null)
        {
            sb.AppendLine($"Biome: {map.Biome.label}");
            sb.AppendLine($"Season of birth: {GenLocalDate.Season(map).Label()}");
            var weather = map.weatherManager?.curWeather;
            if (weather != null) sb.AppendLine($"Weather at birth: {weather.label}");
        }
        sb.AppendLine($"Year: {GenLocalDate.Year(map ?? Find.AnyPlayerHomeMap)}");

        var used = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction
            .Where(p => p != baby && p.RaceProps.Humanlike && p.Name != null)
            .Select(p => p.Name.ToStringShort).Distinct().Take(60).ToList();
        if (used.Count > 0) sb.AppendLine($"Names already used in the colony: {string.Join(", ", used)}");
        var examples = ExampleNames(baby);
        if (examples.Count > 0) sb.AppendLine($"Examples of names typical in this world (for style only, do not copy them): {string.Join(", ", examples)}");
        return sb.ToString();
    }

    private static string BuildNicknameInstruction(Pawn pawn, bool full, int count, string extraRequest, IEnumerable<string> alreadySuggested)
    {
        var sb = new StringBuilder();
        string lang = Constant.Lang;
        string what = full ? "name" : "nickname";
        if (full)
        {
            sb.AppendLine($"Suggest {count} new name candidate(s) for this colonist: a first name and a nickname. Their family name stays the same, so do not include it.");
            sb.AppendLine($"'first' must be at most {MaxFirstLength} characters and 'nick' at most {MaxNickLength} characters. The nickname may be the same as the first name.");
        }
        else
        {
            sb.AppendLine($"Suggest {count} new nickname candidate(s) for this colonist. Their first name and family name stay the same.");
            sb.AppendLine($"Put the nickname in 'nick' (at most {MaxNickLength} characters) and the same value in 'first'.");
        }
        sb.AppendLine("Think about who they are: their backstory, traits, beliefs, personality and the people close to them.");
        sb.AppendLine($"The {what}s must fit the world of RimWorld: a frontier planet in the far future, with people of many cultures. By default, keep the feel of the game's own name lists (see the examples in the context).");
        AppendScriptRules(sb, lang, "the request for this person, or their culture");
        sb.AppendLine($"Write 'meaning' in {lang}: why this {what} suits them, in 1-2 short sentences.");
        sb.AppendLine("Avoid names and nicknames already used by people in the colony.");

        string style = AINamingMod.Settings.NamingStyle;
        if (!style.NullOrEmpty()) sb.AppendLine($"Naming style requested by the player (takes priority over the default style above): {style}");
        if (!extraRequest.NullOrEmpty()) sb.AppendLine($"Additional request for this person (takes priority over the default style above): {extraRequest}");

        var avoid = alreadySuggested?.Where(n => !n.NullOrEmpty()).Distinct().ToList();
        if (avoid != null && avoid.Count > 0)
            sb.AppendLine($"These were already suggested, so suggest different {what}s: {string.Join(", ", avoid)}");

        sb.AppendLine(JsonForm);
        return sb.ToString();
    }

    private static string BuildNicknameContext(Pawn pawn, bool full)
    {
        var sb = new StringBuilder();
        AppendParent(sb, "Person", pawn);
        sb.AppendLine($"Current nickname: {pawn.Name?.ToStringShort ?? pawn.LabelShort}");
        if (pawn.ageTracker != null) sb.AppendLine($"Age: {pawn.ageTracker.AgeBiologicalYears}");
        sb.AppendLine($"Gender: {pawn.gender.GetLabel()}");
        var close = pawn.relations?.DirectRelations?
            .Where(r => r.otherPawn != null && r.otherPawn.RaceProps.Humanlike)
            .Take(8)
            .Select(r => $"{r.def.GetGenderSpecificLabel(r.otherPawn)}: {r.otherPawn.LabelShort}")
            .ToList();
        if (close != null && close.Count > 0) sb.AppendLine($"Close people: {string.Join(", ", close)}");

        sb.AppendLine();
        sb.AppendLine("[Colony]");
        var faction = Faction.OfPlayer;
        if (faction != null) sb.AppendLine($"Colony name: {faction.Name}");
        var used = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_OfPlayerFaction
            .Where(p => p != pawn && p.RaceProps.Humanlike && p.Name != null)
            .Select(p => p.Name.ToStringShort).Distinct().Take(60).ToList();
        if (used.Count > 0) sb.AppendLine($"Names already used in the colony: {string.Join(", ", used)}");
        var examples = ExampleNames(pawn, nicknames: !full);
        if (examples.Count > 0) sb.AppendLine($"Examples of {(full ? "names" : "nicknames")} typical in this world (for style only, do not copy them): {string.Join(", ", examples)}");
        return sb.ToString();
    }

    private static void AppendParent(StringBuilder sb, string role, Pawn parent)
    {
        if (parent == null) return;
        sb.AppendLine();
        sb.AppendLine($"[{role}]");
        sb.AppendLine($"Name: {parent.Name?.ToStringFull ?? parent.LabelShort}");
        if (parent.genes?.Xenotype != null) sb.AppendLine($"Xenotype: {parent.genes.XenotypeLabel}");
        if (parent.story != null)
        {
            var bs = new List<string>();
            if (parent.story.Childhood != null) bs.Add(parent.story.Childhood.TitleCapFor(parent.gender));
            if (parent.story.Adulthood != null) bs.Add(parent.story.Adulthood.TitleCapFor(parent.gender));
            if (bs.Count > 0) sb.AppendLine($"Backstory: {string.Join(", ", bs)}");
            var traits = parent.story.traits?.allTraits?.Select(tr => tr.LabelCap.ToString()).ToList();
            if (traits != null && traits.Count > 0) sb.AppendLine($"Traits: {string.Join(", ", traits)}");
        }
        if (parent.Ideo != null) AppendIdeo(sb, "Ideoligion", parent.Ideo);
        if (parent.RaceProps.Humanlike && parent.Faction != null && parent.Faction.IsPlayer)
        {
            try
            {
                string persona = PersonaService.GetPersonality(parent);
                if (!persona.NullOrEmpty()) sb.AppendLine($"Personality: {persona}");
            }
            catch (Exception) { /* RimTalk persona is optional context */ }
        }
    }

    private static void AppendIdeo(StringBuilder sb, string label, Ideo ideo)
    {
        sb.Append($"{label}: {ideo.name}");
        if (ideo.culture != null) sb.Append($" (culture: {ideo.culture.label})");
        var memes = ideo.memes?.Select(m => m.label).ToList();
        if (memes != null && memes.Count > 0) sb.Append($", memes: {string.Join(", ", memes)}");
        sb.AppendLine();
    }

    /// <summary>Applies a candidate on the main thread. Returns false if the name was not valid.</summary>
    public static bool Apply(Pawn baby, BabyNameCandidate c, bool byAuto)
    {
        string oldShort = baby.LabelShort;
        Name name = baby.Name is NameTriple t
            ? new NameTriple(c.First, c.Nick, t.Last.NullOrEmpty() ? c.First : t.Last)
            : new NameSingle(c.Nick.NullOrEmpty() ? c.First : c.Nick);
        if (!name.IsValid)
        {
            Messages.Message("NameInvalid".Translate(), baby, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        baby.Name = name;
        baby.babyNamingDeadline = -1;
        OnNamed(baby, oldShort, c.Meaning);

        if (byAuto)
        {
            Find.LetterStack.ReceiveLetter(
                "RimTalkAINaming.AutoNamedLabel".Translate(baby.LabelShort),
                "RimTalkAINaming.AutoNamedText".Translate(baby.Named("BABY"), name.ToStringFull, c.Meaning ?? ""),
                LetterDefOf.PositiveEvent, baby);
        }
        else
        {
            Messages.Message("RimTalkAINaming.Named".Translate(baby.Named("BABY"), name.ToStringFull),
                baby, MessageTypeDefOf.PositiveEvent, historical: false);
        }
        return true;
    }

    /// <summary>RimTalk memory bookkeeping after the baby got its final name.</summary>
    public static void OnNamed(Pawn baby, string oldShort, string meaning)
    {
        try
        {
            if (AINamingMod.Settings.UpdateOldMemories) MemoryUtil.RenameInMemories(baby, oldShort);
            if (AINamingMod.Settings.RecordMemory) MemoryUtil.RecordNaming(baby, meaning);
        }
        catch (Exception e)
        {
            Log.Warning($"[RimTalk AI Naming] Could not update RimTalk memories: {e.Message}");
        }
    }
}
