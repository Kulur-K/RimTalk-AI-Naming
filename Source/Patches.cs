using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimTalkBabyNaming;

[HarmonyPatch(typeof(ChoiceLetter_BabyBirth), nameof(ChoiceLetter_BabyBirth.Choices), MethodType.Getter)]
public static class Patch_BabyBirthChoices
{
    private static readonly AccessTools.FieldRef<ChoiceLetter_BabyBirth, Pawn> PawnRef =
        AccessTools.FieldRefAccess<ChoiceLetter_BabyBirth, Pawn>("pawn");

    public static Pawn GetPawn(ChoiceLetter_BabyBirth letter) => PawnRef(letter);

    public static IEnumerable<DiaOption> Postfix(IEnumerable<DiaOption> values, ChoiceLetter_BabyBirth __instance)
    {
        var pawn = PawnRef(__instance);
        // Vanilla yields "Name baby" first in exactly this case. Our options go right after it.
        bool hasVanillaNameOption = !__instance.ArchivedOnly && (pawn?.Faction?.IsPlayer ?? false);
        bool inserted = false;
        foreach (var option in values)
        {
            yield return option;
            if (hasVanillaNameOption && !inserted)
            {
                inserted = true;
                foreach (var own in OwnOptions(pawn)) yield return own;
            }
        }
    }

    private static IEnumerable<DiaOption> OwnOptions(Pawn pawn)
    {
        bool expired = pawn.babyNamingDeadline < Find.TickManager.TicksGame;
        bool busy = NamingComponent.Instance?.IsAutoNaming(pawn) ?? false;
        string reason = expired ? "BabyAlreadyNamed".Translate(pawn).ToString() : "RimTalkBabyNaming.AutoInProgress".Translate().ToString();

        yield return new DiaOption("RimTalkBabyNaming.Option.Consult".Translate())
        {
            action = () => Find.WindowStack.Add(new Dialog_AINameConsult(pawn)),
            disabled = expired || busy || pawn.Dead,
            disabledReason = reason,
            resolveTree = true
        };
        yield return new DiaOption("RimTalkBabyNaming.Option.Delegate".Translate())
        {
            action = () => NamingComponent.Instance?.StartAutoNaming(pawn),
            disabled = expired || busy || pawn.Dead,
            disabledReason = reason,
            resolveTree = true
        };
    }
}

[HarmonyPatch(typeof(ChoiceLetter_BabyBirth), nameof(ChoiceLetter_BabyBirth.Start))]
public static class Patch_BabyBirthStart
{
    public static void Postfix(ChoiceLetter_BabyBirth __instance)
    {
        if (BabyNamingMod.Settings.Mode != NamingMode.AutoDelegate) return;
        var pawn = Patch_BabyBirthChoices.GetPawn(__instance);
        if (pawn == null || pawn.Dead) return;
        NamingComponent.Instance?.StartAutoNaming(pawn);
    }
}

[HarmonyPatch(typeof(ChoiceLetter_BabyBirth), nameof(ChoiceLetter_BabyBirth.ShouldAutomaticallyOpenLetter), MethodType.Getter)]
public static class Patch_BabyBirthAutoOpen
{
    // In auto mode the naming dialog would only get in the way. The letter stays in the stack, so the player can still step in.
    public static void Postfix(ref bool __result)
    {
        if (BabyNamingMod.Settings.Mode == NamingMode.AutoDelegate) __result = false;
    }
}
