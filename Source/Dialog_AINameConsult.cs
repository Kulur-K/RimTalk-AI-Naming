using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimTalkAINaming;

/// <summary>
/// "Consult the AI", opened from the vanilla naming dialog: the AI suggests several names with their meaning.
/// Choosing one only fills the naming dialog's fields. The name is decided by the vanilla Accept button.
/// </summary>
public class Dialog_AINameConsult : Window
{
    private readonly Pawn _pawn;
    private readonly NameMode _mode;
    private readonly Action<BabyNameCandidate> _onPick;
    private readonly Func<bool> _ownerOpen;
    private readonly List<BabyNameCandidate> _candidates = new();
    private readonly List<string> _suggestedSoFar = new();
    private string _extraRequest = "";
    private Task<BabyNameData> _task;
    private bool _failed;
    private Vector2 _scroll;

    private const float RowButtonWidth = 110f;

    public override Vector2 InitialSize => new(640f, 620f);

    /// <param name="onPick">Called with the chosen candidate. Fills the naming dialog.</param>
    /// <param name="ownerOpen">While this returns true the naming dialog is still open. Otherwise this window closes.</param>
    public Dialog_AINameConsult(Pawn pawn, NameMode mode, Action<BabyNameCandidate> onPick, Func<bool> ownerOpen)
    {
        _pawn = pawn;
        _mode = mode;
        _onPick = onPick;
        _ownerOpen = ownerOpen;
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
        doCloseX = true;
        StartRequest();
    }

    private void StartRequest()
    {
        _failed = false;
        _task = NamingService.RequestNames(_pawn, _mode, Mathf.Clamp(AINamingMod.Settings.CandidateCount, 1, 8), _extraRequest, _suggestedSoFar);
    }

    private bool Busy => _task != null && !_task.IsCompleted;

    private void Poll()
    {
        if (_task == null || !_task.IsCompleted) return;
        var data = _task.Status == TaskStatus.RanToCompletion ? _task.Result : null;
        _task = null;
        var cleaned = NamingService.Clean(data);
        if (cleaned.Count == 0)
        {
            _failed = true;
            return;
        }
        _candidates.Clear();
        _candidates.AddRange(cleaned);
        _suggestedSoFar.AddRange(cleaned.Select(c => _mode == NameMode.Nickname ? c.Nick : c.First));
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
        string titleKey = _mode switch
        {
            NameMode.Baby => "RimTalkAINaming.Consult.Title",
            NameMode.Full => "RimTalkAINaming.Consult.TitleFull",
            _ => "RimTalkAINaming.Consult.TitleNick"
        };
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 35f), titleKey.Translate(NamingService.FullName(_pawn)));
        y += 38f;
        Text.Font = GameFont.Small;

        string sub = _mode == NameMode.Baby
            ? "RimTalkAINaming.Consult.Parents".Translate(
                NamingService.FullName(_pawn.GetMother()) ?? "Unknown".Translate().ToString(),
                NamingService.FullName(_pawn.GetFather()) ?? "Unknown".Translate().ToString()).ToString()
            : (_mode == NameMode.Full ? "RimTalkAINaming.Consult.KeepLast" : "RimTalkAINaming.Consult.NickOnly").Translate().ToString();
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), sub);
        y += 28f;

        // Extra request
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), "RimTalkAINaming.Consult.Request".Translate());
        y += 24f;
        var requestRect = new Rect(inRect.x, y, inRect.width - 170f, 30f);
        _extraRequest = Widgets.TextField(requestRect, _extraRequest ?? "");
        var askRect = new Rect(requestRect.xMax + 10f, y, 160f, 30f);
        string askLabel = _candidates.Count == 0 ? "RimTalkAINaming.Consult.Ask" : "RimTalkAINaming.Consult.AskAgain";
        if (Widgets.ButtonText(askRect, askLabel.Translate(), active: !Busy) && !Busy)
            StartRequest();
        y += 34f;
        Text.Font = GameFont.Tiny;
        GUI.color = Color.gray;
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 20f), "RimTalkAINaming.Consult.RequestHint".Translate());
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
        y += 24f;

        // Candidates
        var bottomHeight = 40f;
        var listRect = new Rect(inRect.x, y, inRect.width, inRect.yMax - y - bottomHeight);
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
    }

    private void DrawCandidates(Rect rect)
    {
        float textWidth = rect.width - RowButtonWidth - 16f - 10f;
        var heights = new List<float>();
        float total = 0f;
        foreach (var c in _candidates)
        {
            float h = Mathf.Max(40f, 26f + Text.CalcHeight(c.Meaning ?? "", textWidth) + 8f);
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

            var nameRect = new Rect(row.x + 4f, row.y + 2f, textWidth, 26f);
            string shown = DisplayName(c);
            Widgets.Label(nameRect, shown.Colorize(ColoredText.NameColor));
            // The Latin spelling the AI started from, when it differs from what goes into the field.
            string written = _mode == NameMode.Nickname ? c.Nick : c.First;
            if (!c.Latin.NullOrEmpty() && c.Latin != written)
            {
                float w = Text.CalcSize(shown).x;
                Text.Font = GameFont.Tiny;
                GUI.color = Color.gray;
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label(new Rect(nameRect.x + w + 8f, nameRect.y, Mathf.Max(0f, textWidth - w - 8f), 24f), c.Latin);
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
            }
            var meaningRect = new Rect(row.x + 4f, row.y + 26f, textWidth, row.height - 26f);
            GUI.color = new Color(0.85f, 0.85f, 0.85f);
            Widgets.Label(meaningRect, c.Meaning ?? "");
            GUI.color = Color.white;

            var pick = new Rect(row.xMax - RowButtonWidth, row.y + 4f, RowButtonWidth, 28f);
            if (Widgets.ButtonText(pick, "RimTalkAINaming.Consult.Pick".Translate()))
            {
                _onPick?.Invoke(c);
                Close();
            }
            y += heights[i] + 6f;
        }
        Widgets.EndScrollView();
    }

    private string DisplayName(BabyNameCandidate c)
    {
        if (_mode == NameMode.Nickname) return c.Nick;
        return c.Nick.NullOrEmpty() || c.Nick == c.First ? c.First : "RimTalkAINaming.NameWithNick".Translate(c.First, c.Nick).ToString();
    }
}
