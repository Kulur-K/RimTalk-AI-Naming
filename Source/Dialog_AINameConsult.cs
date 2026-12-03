using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimTalkAINaming;

/// <summary>
/// "Consult the AI", opened from the vanilla naming dialog. It shows the same fields as the naming dialog
/// (first name, nickname, family name, title). Fields the naming dialog cannot edit are gray and fixed.
/// Each editable field has a "let the AI decide" box: the AI makes up only the checked fields and fits them to the rest.
/// Choosing a candidate fills the fields here and keeps them. "Apply to name dialog" writes all fields back to the
/// naming dialog; the name is decided by the vanilla Accept button.
/// </summary>
public class Dialog_AINameConsult : Window
{
    private readonly Pawn _pawn;
    private readonly bool _baby;
    private readonly List<NameField> _fields;
    private readonly Action<List<NameField>, BabyNameCandidate> _onApply;
    private readonly Func<bool> _ownerOpen;
    private readonly List<BabyNameCandidate> _candidates = new();
    /// <summary>The fields the shown candidates were made for (the locks may change after asking).</summary>
    private List<NameField> _askedFor = new();
    private readonly List<string> _suggestedSoFar = new();
    /// <summary>Per field, the meaning of the candidate last picked for it.</summary>
    private readonly Dictionary<NameFieldKind, string> _meanings = new();
    private string _extraRequest = "";
    private Task<BabyNameData> _task;
    private bool _failed;
    private Vector2 _scroll;

    private const float RowButtonWidth = 110f;
    private const float FieldRowHeight = 30f;
    private const float LabelWidth = 130f;
    private const float AiColumnWidth = 100f;

    public override Vector2 InitialSize => new(660f, Mathf.Min(UI.screenHeight - 40f, 620f + (FieldRowHeight + 4f) * (_fields?.Count ?? 0)));

    /// <param name="fields">The naming dialog's fields (copies). Default locks are already set.</param>
    /// <param name="onApply">Called with all fields and the combined meaning (as a candidate). Writes the fields back to the naming dialog.</param>
    /// <param name="ownerOpen">While this returns true the naming dialog is still open. Otherwise this window closes.</param>
    public Dialog_AINameConsult(Pawn pawn, bool baby, List<NameField> fields, Action<List<NameField>, BabyNameCandidate> onApply, Func<bool> ownerOpen)
    {
        _pawn = pawn;
        _baby = baby;
        _fields = fields;
        _onApply = onApply;
        _ownerOpen = ownerOpen;
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
        doCloseX = true;
    }

    private bool CanAsk => _fields.Any(f => f.Generate);

    private void StartRequest()
    {
        _failed = false;
        _askedFor = _fields.Select(f => f.Clone()).ToList();
        _task = NamingService.RequestFields(_pawn, _baby, _askedFor, Mathf.Clamp(AINamingMod.Settings.CandidateCount, 1, 8), _extraRequest, _suggestedSoFar);
    }

    private bool Busy => _task != null && !_task.IsCompleted;

    private void Poll()
    {
        if (_task == null || !_task.IsCompleted) return;
        var data = _task.Status == TaskStatus.RanToCompletion ? _task.Result : null;
        _task = null;
        var cleaned = NamingService.CleanFields(data, _askedFor);
        if (cleaned.Count == 0)
        {
            _failed = true;
            _candidates.Clear();
            return;
        }
        _candidates.Clear();
        _candidates.AddRange(cleaned);
        foreach (var c in cleaned)
            foreach (var f in _askedFor.Where(f => f.Generate))
                _suggestedSoFar.Add(c.Get(f.Kind));
        _scroll = Vector2.zero;
    }

    public override void DoWindowContents(Rect inRect)
    {
        Poll();
        if (_pawn == null || _pawn.Destroyed || (_ownerOpen != null && !_ownerOpen()))
        {
            Close();
            return;
        }

        float y = inRect.y;
        Text.Font = GameFont.Medium;
        string titleKey = _baby ? "RimTalkAINaming.Consult.Title" : "RimTalkAINaming.Consult.TitleFull";
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 35f), titleKey.Translate(NamingService.FullName(_pawn)));
        y += 38f;
        Text.Font = GameFont.Small;

        if (_baby)
        {
            string parents = "RimTalkAINaming.Consult.Parents".Translate(
                NamingService.FullName(_pawn.GetMother()) ?? "Unknown".Translate().ToString(),
                NamingService.FullName(_pawn.GetFather()) ?? "Unknown".Translate().ToString());
            Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), parents);
            y += 28f;
        }

        // Fields, with a column header over the "let the AI decide" boxes
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.LowerCenter;
        Widgets.Label(new Rect(inRect.xMax - AiColumnWidth, y, AiColumnWidth, 20f), "RimTalkAINaming.Consult.ByAI".Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        y += 20f;
        foreach (var f in _fields)
        {
            DrawField(new Rect(inRect.x, y, inRect.width, FieldRowHeight), f);
            y += FieldRowHeight + 4f;
        }
        Text.Font = GameFont.Tiny;
        GUI.color = Color.gray;
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 20f), "RimTalkAINaming.Consult.FieldsHint".Translate());
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        y += 26f;

        // Extra request
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), "RimTalkAINaming.Consult.Request".Translate());
        y += 24f;
        var requestRect = new Rect(inRect.x, y, inRect.width - 190f, 30f);
        _extraRequest = Widgets.TextField(requestRect, _extraRequest ?? "");
        var askRect = new Rect(requestRect.xMax + 10f, y, 180f, 30f);
        string askLabel = _candidates.Count == 0 ? "RimTalkAINaming.Consult.Ask" : "RimTalkAINaming.Consult.AskAgain";
        bool canAsk = CanAsk && !Busy;
        if (Widgets.ButtonText(askRect, askLabel.Translate(), active: canAsk) && canAsk)
            StartRequest();
        if (!CanAsk) TooltipHandler.TipRegion(askRect, "RimTalkAINaming.Consult.NoneByAI".Translate());
        y += 34f;
        Text.Font = GameFont.Tiny;
        GUI.color = Color.gray;
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 20f), "RimTalkAINaming.Consult.RequestHint".Translate());
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        y += 24f;

        // Candidates
        var bottomHeight = 40f;
        var listRect = new Rect(inRect.x, y, inRect.width, Mathf.Max(60f, inRect.yMax - y - bottomHeight));
        Widgets.DrawMenuSection(listRect);
        var inner = listRect.ContractedBy(8f);
        if (Busy)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(inner, "RimTalkAINaming.Consult.Thinking".Translate() + GenText.MarchingEllipsis());
            Text.Anchor = TextAnchor.UpperLeft;
        }
        else if (_candidates.Count == 0)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(inner, (_failed ? "RimTalkAINaming.Failed" : "RimTalkAINaming.Consult.Empty").Translate());
            Text.Anchor = TextAnchor.UpperLeft;
        }
        else
        {
            DrawCandidates(inner);
        }

        var close = new Rect(inRect.xMax - 160f, inRect.yMax - 35f, 160f, 35f);
        if (Widgets.ButtonText(close, "Close".Translate()))
            Close();
        var apply = new Rect(close.x - 10f - 220f, close.y, 220f, 35f);
        if (Widgets.ButtonText(apply, "RimTalkAINaming.Consult.Apply".Translate()))
        {
            UI.UnfocusCurrentControl();
            _onApply?.Invoke(_fields, new BabyNameCandidate { Meaning = CombinedMeaning() });
            Close();
        }
    }

    /// <summary>The meanings of the candidates picked for the fields as they are now, in field order, without repeats.</summary>
    private string CombinedMeaning()
    {
        var parts = new List<string>();
        foreach (var f in _fields)
            if (_meanings.TryGetValue(f.Kind, out var m) && !m.NullOrEmpty() && !parts.Contains(m)) parts.Add(m);
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static string Label(NameFieldKind kind) => kind switch
    {
        NameFieldKind.First => "RimTalkAINaming.Field.First".Translate(),
        NameFieldKind.Nick => "RimTalkAINaming.Field.Nick".Translate(),
        NameFieldKind.Last => "RimTalkAINaming.Field.Last".Translate(),
        _ => "RimTalkAINaming.Field.Title".Translate()
    };

    private void DrawField(Rect row, NameField f)
    {
        var labelRect = new Rect(row.x, row.y, LabelWidth, row.height);
        var valueRect = new Rect(labelRect.xMax, row.y, row.width - LabelWidth - AiColumnWidth - 10f, row.height);
        var aiRect = new Rect(row.xMax - AiColumnWidth, row.y, AiColumnWidth, row.height);

        if (!f.Editable) GUI.color = Color.gray;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(labelRect, Label(f.Kind));
        if (f.Editable)
        {
            Text.Anchor = TextAnchor.UpperLeft;
            string typed = Widgets.TextField(valueRect, f.Value ?? "");
            if (f.MaxLength > 0 && typed.Length > f.MaxLength) typed = typed.Substring(0, f.MaxLength);
            if (typed != f.Value)
            {
                f.Value = typed;
                f.AiDecides = false; // what the player typed is kept
                _meanings.Remove(f.Kind); // no longer the AI's suggestion
            }
        }
        else
        {
            Widgets.Label(valueRect, f.Value ?? "");
        }
        Text.Anchor = TextAnchor.UpperLeft;

        // Checked = the AI thinks this one up. Unchecked = kept as it is. Fields the dialog cannot edit get no box.
        if (f.Editable)
        {
            bool aiDecides = f.AiDecides;
            const float box = 24f;
            Widgets.Checkbox(aiRect.center.x - box / 2f, aiRect.center.y - box / 2f, ref aiDecides, box);
            f.AiDecides = aiDecides;
        }
        else
        {
            TooltipHandler.TipRegion(row, "RimTalkAINaming.Consult.NotEditable".Translate());
        }
        GUI.color = Color.white;
    }

    private void DrawCandidates(Rect rect)
    {
        var gen = _askedFor.Where(f => f.Generate).ToList();
        float textWidth = rect.width - RowButtonWidth - 16f - 10f;
        var lines = new List<string>();
        var heights = new List<float>();
        float total = 0f;
        foreach (var c in _candidates)
        {
            string line = CandidateLine(c, gen);
            lines.Add(line);
            float nameH = Mathf.Max(26f, Text.CalcHeight(line, textWidth));
            float h = Mathf.Max(40f, nameH + Text.CalcHeight(c.Meaning ?? "", textWidth) + 8f);
            heights.Add(h);
            total += h + 6f;
        }

        var view = new Rect(0f, 0f, rect.width - 16f, total);
        Widgets.BeginScrollView(rect, ref _scroll, view);
        float y = 0f;
        for (int i = 0; i < _candidates.Count; i++)
        {
            var c = _candidates[i];
            var row = new Rect(0f, y, view.width, heights[i]);
            if (i % 2 == 1) Widgets.DrawLightHighlight(row);

            float nameH = Mathf.Max(26f, Text.CalcHeight(lines[i], textWidth));
            Widgets.Label(new Rect(row.x + 4f, row.y + 2f, textWidth, nameH), lines[i]);
            var meaningRect = new Rect(row.x + 4f, row.y + 2f + nameH, textWidth, row.height - nameH - 2f);
            GUI.color = new Color(0.85f, 0.85f, 0.85f);
            Widgets.Label(meaningRect, c.Meaning ?? "");
            GUI.color = Color.white;

            var pick = new Rect(row.xMax - RowButtonWidth, row.y + 4f, RowButtonWidth, 28f);
            if (Widgets.ButtonText(pick, "RimTalkAINaming.Consult.Pick".Translate()))
            {
                // Only fills the fields above and keeps them (unchecks "let the AI decide"). The list stays, so another
                // candidate can still be picked. "Apply to name dialog" writes the fields back.
                UI.UnfocusCurrentControl(); // a focused text field would keep showing its old text
                foreach (var f in gen)
                {
                    var target = _fields.FirstOrDefault(x => x.Kind == f.Kind);
                    if (target == null) continue;
                    target.Value = c.Get(f.Kind);
                    target.AiDecides = false;
                    _meanings[f.Kind] = c.Meaning;
                }
            }
            y += heights[i] + 6f;
        }
        Widgets.EndScrollView();
    }

    /// <summary>Only the fields the AI made, e.g. "First name: Ellis (Ellis)  Nickname: Elle". Latin spelling only for names.</summary>
    private static string CandidateLine(BabyNameCandidate c, List<NameField> gen)
    {
        var parts = new List<string>();
        foreach (var f in gen)
        {
            string v = c.Get(f.Kind) ?? "";
            string part = v.Colorize(ColoredText.NameColor);
            string latin = f.IsName ? c.GetLatin(f.Kind) : null;
            if (!latin.NullOrEmpty() && latin != v) part += " " + $"({latin})".Colorize(Color.gray);
            if (gen.Count > 1) part = Label(f.Kind) + ": " + part;
            parts.Add(part);
        }
        return string.Join("    ", parts);
    }
}