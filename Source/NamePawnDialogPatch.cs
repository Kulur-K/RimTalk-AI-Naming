using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace RimTalkAINaming;

/// <summary>
/// Adds an "AI consult..." row to the vanilla naming dialog, right above Cancel/Accept.
/// The consult window shows the dialog's fields; the AI's choice only fills the editable ones. Vanilla Accept decides the name.
///
/// Placement: a transpiler inserts our row into vanilla's own row layout (RectAggregator), just before the
/// small gap above the Cancel/Accept row, so vanilla sizes the window itself. If that spot cannot be found,
/// the row is drawn under Cancel/Accept instead and the window is grown by hand (fallback).
/// Dialog internals are read by reflection; if any is missing the row is not shown at all.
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

    /// <summary>True when the transpiler placed our row inside vanilla's layout.</summary>
    private static bool _inserted;
    private static bool _warned;

    private static bool Usable =>
        PawnField != null && NamesField != null
        && CurrentField != null && EditableField != null && IndexField != null;

    private const float ButtonHeight = 30f;
    private const float GapSpacerHeight = 17.5f; // vanilla's gap row above Cancel/Accept

    // ---------- Transpiler: our row just before vanilla's gap row ----------

    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = new List<CodeInstruction>(instructions);
        var newRow = AccessTools.Method(typeof(RectAggregator), nameof(RectAggregator.NewRow));
        var insert = AccessTools.Method(typeof(NamePawnDialogPatch), nameof(InsertRow));
        for (int i = 0; i < codes.Count; i++)
        {
            if (!codes[i].Calls(newRow)) continue;
            // ... ldloca agg; ldc.r4 17.5; [ldc.i4 justification]; call NewRow
            int gap = -1;
            for (int j = i - 1; j >= Math.Max(0, i - 3); j--)
            {
                if (codes[j].opcode == OpCodes.Ldc_R4 && codes[j].operand is float f && Mathf.Abs(f - GapSpacerHeight) < 0.01f) { gap = j; break; }
            }
            if (gap < 1) continue;
            var load = codes[gap - 1];
            if (load.opcode != OpCodes.Ldloca && load.opcode != OpCodes.Ldloca_S) continue;

            var injected = new List<CodeInstruction>
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(load.opcode, load.operand),
                new CodeInstruction(OpCodes.Call, insert)
            };
            injected[0].labels.AddRange(load.labels);
            load.labels.Clear();
            injected[0].blocks.AddRange(load.blocks);
            load.blocks.Clear();
            codes.InsertRange(gap - 1, injected);
            _inserted = true;
            return codes;
        }
        Log.Warning("[RimTalk AI Naming] Could not find the naming dialog's button row. The AI row is drawn under Cancel/Accept instead.");
        return codes;
    }

    /// <summary>Called from inside vanilla's DoWindowContents, with vanilla's row layout.</summary>
    public static void InsertRow(Dialog_NamePawn dialog, ref RectAggregator rows)
    {
        try
        {
            if (!TryGetContext(dialog, out var pawn, out var baby, out var state)) return;
            float width = rows.Rect.width;
            float height = RowHeight(state, width, out string meaning);
            Rect rect = rows.NewRow(height);
            DrawRow(dialog, pawn, baby, state, rect, meaning);
        }
        catch (Exception e)
        {
            ResetText();
            WarnOnce(e);
        }
    }

    // ---------- Fallback: under Cancel/Accept ----------

    public static void Postfix(Dialog_NamePawn __instance, Rect inRect)
    {
        if (_inserted) return;
        try
        {
            if (SizeField == null || SetSizeAndPosition == null || SizeField.FieldType != typeof(Vector2)) return;
            if (!TryGetContext(__instance, out var pawn, out var baby, out var state)) return;
            float height = RowHeight(state, inRect.width, out string meaning);
            float extra = 6f + height;

            bool ready = state.LastSize > 0f;
            Resize(__instance, state, extra);
            if (!ready) return; // first frame: the window grows next frame, draw from then on

            DrawRow(__instance, pawn, baby, state, new Rect(inRect.x, inRect.yMax - height, inRect.width, height), meaning);
        }
        catch (Exception e)
        {
            ResetText();
            WarnOnce(e);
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

    // ---------- Shared ----------

    private static bool TryGetContext(Dialog_NamePawn dialog, out Pawn pawn, out bool baby, out State state)
    {
        pawn = null;
        baby = false;
        state = null;
        if (!Usable) return false;
        pawn = PawnField.GetValue(dialog) as Pawn;
        if (pawn == null || !pawn.RaceProps.Humanlike || pawn.Name == null) return false;
        if (!ReadFields(dialog).Any(f => f.Editable)) return false;
        baby = pawn.babyNamingDeadline >= Find.TickManager.TicksGame;
        var p = pawn;
        state = States.GetValue(dialog, _ => new State { OldShort = p.LabelShort });
        return true;
    }

    /// <summary>The dialog's fields as it shows them right now (first name, nickname, family name, title).</summary>
    private static List<NameField> ReadFields(Dialog_NamePawn dialog)
    {
        var result = new List<NameField>();
        if (NamesField.GetValue(dialog) is not IList names) return result;
        foreach (var ctx in names)
        {
            if (ctx == null) continue;
            int index = (int)IndexField.GetValue(ctx);
            var kind = NameField.KindFor(index);
            if (kind == null || result.Any(f => f.Kind == kind.Value)) continue;
            result.Add(new NameField
            {
                Kind = kind.Value,
                NameIndex = index,
                Value = CurrentField.GetValue(ctx) as string ?? "",
                Editable = (bool)EditableField.GetValue(ctx),
                MaxLength = MaxLengthField != null ? (int)MaxLengthField.GetValue(ctx) : 0
            });
        }
        // Same order as the naming dialog: first, nick, last, title.
        return result.OrderBy(f => (int)f.Kind).ToList();
    }

    private static float RowHeight(State state, float width, out string meaning)
    {
        meaning = state.Meaning.NullOrEmpty() ? null : "RimTalkAINaming.Dialog.Meaning".Translate(state.Meaning).ToString();
        if (meaning == null) return ButtonHeight;
        Text.Font = GameFont.Tiny;
        float h = Text.CalcHeight(meaning, width);
        Text.Font = GameFont.Small;
        return ButtonHeight + 2f + h;
    }

    private static void DrawRow(Dialog_NamePawn dialog, Pawn pawn, bool baby, State state, Rect rect, string meaning)
    {
        Text.Font = GameFont.Small;
        var button = new Rect(rect.x, rect.y, 180f, ButtonHeight);
        if (Widgets.ButtonText(button, "RimTalkAINaming.Dialog.Consult".Translate()))
        {
            var fields = ReadFields(dialog);
            NameFieldsUtil.ApplyDefaultLocks(fields, baby);
            Find.WindowStack.Add(new Dialog_AINameConsult(pawn, baby, fields,
                (final, c) => Fill(dialog, pawn, baby, final, c),
                () => Find.WindowStack.IsOpen(dialog)));
        }
        Text.Font = GameFont.Tiny;
        GUI.color = Color.gray;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(button.xMax + 10f, rect.y, rect.width - button.width - 10f, ButtonHeight), "RimTalkAINaming.Dialog.Hint".Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
        if (meaning != null)
            Widgets.Label(new Rect(rect.x, rect.y + ButtonHeight + 2f, rect.width, rect.height - ButtonHeight - 2f), meaning);
        Text.Font = GameFont.Small;
    }

    /// <summary>Writes the consult window's fields back into the dialog's editable fields.</summary>
    private static void Fill(Dialog_NamePawn dialog, Pawn pawn, bool baby, List<NameField> fields, BabyNameCandidate c)
    {
        try
        {
            if (NamesField.GetValue(dialog) is not IList names) return;
            UI.UnfocusCurrentControl(); // a focused text field would keep showing its old text
            foreach (var ctx in names)
            {
                if (ctx == null || !(bool)EditableField.GetValue(ctx)) continue;
                int index = (int)IndexField.GetValue(ctx);
                var field = fields.FirstOrDefault(f => f.NameIndex == index);
                if (field == null) continue;
                string value = field.Value;
                if (value.NullOrEmpty() && field.Kind != NameFieldKind.Title) continue; // never blank a name
                value ??= "";
                int max = MaxLengthField != null ? (int)MaxLengthField.GetValue(ctx) : 0;
                if (max > 0 && value.Length > max) value = value.Substring(0, max);
                CurrentField.SetValue(ctx, value);
            }

            var state = States.GetValue(dialog, _ => new State { OldShort = pawn.LabelShort });
            state.Meaning = c?.Meaning;
            // Babies: RimTalk memories are written once vanilla Accept names the baby (deadline becomes -1).
            if (baby)
            {
                var named = new BabyNameCandidate
                {
                    First = fields.FirstOrDefault(f => f.Kind == NameFieldKind.First)?.Value,
                    Nick = fields.FirstOrDefault(f => f.Kind == NameFieldKind.Nick)?.Value,
                    Meaning = c?.Meaning
                };
                NamingComponent.Instance?.WatchManualNaming(pawn, state.OldShort, named);
            }
        }
        catch (Exception e)
        {
            Log.Warning($"[RimTalk AI Naming] Could not fill the naming dialog: {e.Message}");
        }
    }

    private static void ResetText()
    {
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private static void WarnOnce(Exception e)
    {
        if (_warned) return;
        _warned = true;
        Log.Warning($"[RimTalk AI Naming] Naming dialog AI row disabled: {e.Message}");
    }
}