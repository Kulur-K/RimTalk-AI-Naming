using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace RimTalkAINaming;

/// <summary>
/// Adds an "AI consult..." row under the vanilla naming dialog (babies, and adults' nickname).
/// The AI's choice only fills the dialog's editable fields; vanilla Accept decides the name.
/// Everything is looked up by reflection and the row is simply not shown if the dialog's insides changed.
/// </summary>
[HarmonyPatch(typeof(Dialog_NamePawn), nameof(Dialog_NamePawn.DoWindowContents))]
public static class NamePawnDialogPatch
{
    private class State
    {
        public string OldShort;
        public string Meaning;
        public float LastSize = -1f;
        public float LastExtra;
    }

    private static readonly ConditionalWeakTable<Dialog_NamePawn, State> States = new();

    private static readonly FieldInfo PawnField = AccessTools.Field(typeof(Dialog_NamePawn), "pawn");
    private static readonly FieldInfo NamesField = AccessTools.Field(typeof(Dialog_NamePawn), "names");
    private static readonly FieldInfo SizeField = AccessTools.Field(typeof(Dialog_NamePawn), "size");
    private static readonly MethodInfo SetSizeAndPosition = AccessTools.Method(typeof(Window), "SetInitialSizeAndPosition");
    private static readonly Type ContextType = AccessTools.Inner(typeof(Dialog_NamePawn), "NameContext");
    private static readonly FieldInfo CurrentField = ContextType == null ? null : AccessTools.Field(ContextType, "current");
    private static readonly FieldInfo EditableField = ContextType == null ? null : AccessTools.Field(ContextType, "editable");
    private static readonly FieldInfo IndexField = ContextType == null ? null : AccessTools.Field(ContextType, "nameIndex");
    private static readonly FieldInfo MaxLengthField = ContextType == null ? null : AccessTools.Field(ContextType, "maximumNameLength");

    private static bool _warned;

    private static bool Usable =>
        PawnField != null && NamesField != null && SizeField != null && SetSizeAndPosition != null
        && CurrentField != null && EditableField != null && IndexField != null
        && SizeField.FieldType == typeof(Vector2);

    private const float RowHeight = 30f;
    private const float Gap = 6f;

    public static void Postfix(Dialog_NamePawn __instance, Rect inRect)
    {
        try
        {
            if (!Usable) return;
            var pawn = PawnField.GetValue(__instance) as Pawn;
            if (pawn == null || !pawn.RaceProps.Humanlike || pawn.Name == null) return;
            var mode = ModeFor(__instance, pawn);
            if (mode == null) return;

            var state = States.GetValue(__instance, _ => new State { OldShort = pawn.LabelShort });

            float textWidth = inRect.width;
            Text.Font = GameFont.Tiny;
            string meaning = state.Meaning.NullOrEmpty() ? null : "RimTalkAINaming.Dialog.Meaning".Translate(state.Meaning).ToString();
            float meaningHeight = meaning == null ? 0f : Text.CalcHeight(meaning, textWidth) + 2f;
            Text.Font = GameFont.Small;
            float extra = Gap + RowHeight + meaningHeight;

            bool ready = state.LastSize > 0f;
            Resize(__instance, state, extra);
            if (!ready) return; // first frame: the window grows next frame, draw from then on

            float y = inRect.yMax - extra + Gap;
            var button = new Rect(inRect.x, y, 180f, RowHeight);
            if (Widgets.ButtonText(button, "RimTalkAINaming.Dialog.Consult".Translate()))
            {
                var dialog = __instance;
                var m = mode.Value;
                Find.WindowStack.Add(new Dialog_AINameConsult(pawn, m,
                    c => Fill(dialog, pawn, m, c),
                    () => Find.WindowStack.IsOpen(dialog)));
            }
            Text.Font = GameFont.Tiny;
            GUI.color = Color.gray;
            Text.Anchor = TextAnchor.MiddleLeft;
            string hint = (mode == NameMode.Baby ? "RimTalkAINaming.Dialog.Hint" : "RimTalkAINaming.Dialog.HintNick").Translate();
            Widgets.Label(new Rect(button.xMax + 10f, y, inRect.width - button.width - 10f, RowHeight), hint);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            if (meaning != null)
                Widgets.Label(new Rect(inRect.x, y + RowHeight + 2f, textWidth, meaningHeight), meaning);
            Text.Font = GameFont.Small;
        }
        catch (Exception e)
        {
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            if (!_warned)
            {
                _warned = true;
                Log.Warning($"[RimTalk AI Naming] Naming dialog button disabled: {e.Message}");
            }
        }
    }

    /// <summary>
    /// Vanilla fits the window to its own rows every frame. Our row is added on top of that.
    /// If vanilla left the size alone since our last change, only a change in our row height is applied.
    /// </summary>
    private static void Resize(Dialog_NamePawn dialog, State state, float extra)
    {
        var size = (Vector2)SizeField.GetValue(dialog);
        float target;
        if (state.LastSize > 0f && Mathf.Abs(size.y - state.LastSize) < 0.5f)
        {
            if (Mathf.Abs(extra - state.LastExtra) < 0.5f) return;
            target = size.y + extra - state.LastExtra;
        }
        else
        {
            target = size.y + extra;
        }
        size.y = Mathf.Ceil(target);
        SizeField.SetValue(dialog, size);
        state.LastSize = size.y;
        state.LastExtra = extra;
        SetSizeAndPosition.Invoke(dialog, null);
    }

    /// <summary>Baby (first name editable during the naming window) or nickname only. Null when nothing we fill is editable.</summary>
    private static NameMode? ModeFor(Dialog_NamePawn dialog, Pawn pawn)
    {
        if (NamesField.GetValue(dialog) is not IList names) return null;
        bool first = false, nick = false;
        foreach (var ctx in names)
        {
            if (ctx == null || !(bool)EditableField.GetValue(ctx)) continue;
            int index = (int)IndexField.GetValue(ctx);
            if (index == 0) first = true;
            else if (index == 1) nick = true;
        }
        if (first && pawn.Name is NameTriple && pawn.babyNamingDeadline >= Find.TickManager.TicksGame) return NameMode.Baby;
        if (nick || (first && pawn.Name is NameSingle)) return NameMode.Nickname;
        return null;
    }

    private static void Fill(Dialog_NamePawn dialog, Pawn pawn, NameMode mode, BabyNameCandidate c)
    {
        try
        {
            if (NamesField.GetValue(dialog) is not IList names) return;
            UI.UnfocusCurrentControl(); // a focused text field would keep showing its old text
            foreach (var ctx in names)
            {
                if (ctx == null || !(bool)EditableField.GetValue(ctx)) continue;
                int index = (int)IndexField.GetValue(ctx);
                string value = null;
                if (pawn.Name is NameSingle) value = index == 0 || index == 1 ? (mode == NameMode.Baby ? c.First : c.Nick) : null;
                else if (index == 0 && mode == NameMode.Baby) value = c.First;
                else if (index == 1) value = c.Nick;
                if (value.NullOrEmpty()) continue;
                int max = MaxLengthField != null ? (int)MaxLengthField.GetValue(ctx) : 0;
                if (max > 0 && value.Length > max) value = value.Substring(0, max);
                CurrentField.SetValue(ctx, value);
            }

            var state = States.GetValue(dialog, _ => new State { OldShort = pawn.LabelShort });
            state.Meaning = c.Meaning;
            // Babies: RimTalk memories are written once vanilla Accept names the baby (deadline becomes -1).
            if (mode == NameMode.Baby) NamingComponent.Instance?.WatchManualNaming(pawn, state.OldShort, c);
        }
        catch (Exception e)
        {
            Log.Warning($"[RimTalk AI Naming] Could not fill the naming dialog: {e.Message}");
        }
    }
}
