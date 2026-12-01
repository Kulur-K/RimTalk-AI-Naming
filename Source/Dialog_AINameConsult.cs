using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimTalkBabyNaming;

/// <summary>"Consult the AI": the AI suggests several names with their meaning, the player picks or tweaks one.</summary>
public class Dialog_AINameConsult : Window
{
    private readonly Pawn _baby;
    private readonly string _oldShort;
    private readonly List<BabyNameCandidate> _candidates = new();
    private readonly List<string> _suggestedSoFar = new();
    private string _extraRequest = "";
    private Task<BabyNameData> _task;
    private bool _failed;
    private Vector2 _scroll;

    private const float RowButtonWidth = 110f;

    public override Vector2 InitialSize => new(640f, 640f);

    public Dialog_AINameConsult(Pawn baby)
    {
        _baby = baby;
        _oldShort = baby.LabelShort;
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
        doCloseX = true;
        StartRequest();
    }

    private void StartRequest()
    {
        _failed = false;
        _task = NamingService.RequestNames(_baby, Mathf.Clamp(BabyNamingMod.Settings.CandidateCount, 1, 8), _extraRequest, _suggestedSoFar);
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
        _suggestedSoFar.AddRange(cleaned.Select(c => c.First));
        _scroll = Vector2.zero;
    }

    public override void DoWindowContents(Rect inRect)
    {
        Poll();
        if (!NamingService.CanName(_baby))
        {
            Close();
            return;
        }

        float y = inRect.y;
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 35f), "RimTalkBabyNaming.Consult.Title".Translate(NamingService.FullName(_baby)));
        y += 38f;
        Text.Font = GameFont.Small;

        string parents = "RimTalkBabyNaming.Consult.Parents".Translate(
            NamingService.FullName(_baby.GetMother()) ?? "Unknown".Translate().ToString(),
            NamingService.FullName(_baby.GetFather()) ?? "Unknown".Translate().ToString());
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), parents);
        y += 28f;

        // Extra request for this baby
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 24f), "RimTalkBabyNaming.Consult.Request".Translate());
        y += 24f;
        var requestRect = new Rect(inRect.x, y, inRect.width - 170f, 30f);
        _extraRequest = Widgets.TextField(requestRect, _extraRequest ?? "");
        var askRect = new Rect(requestRect.xMax + 10f, y, 160f, 30f);
        string askLabel = _candidates.Count == 0 ? "RimTalkBabyNaming.Consult.Ask" : "RimTalkBabyNaming.Consult.AskAgain";
        if (Widgets.ButtonText(askRect, askLabel.Translate(), active: !Busy) && !Busy)
            StartRequest();
        y += 34f;
        Text.Font = GameFont.Tiny;
        GUI.color = Color.gray;
        Widgets.Label(new Rect(inRect.x, y, inRect.width, 20f), "RimTalkBabyNaming.Consult.RequestHint".Translate());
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
            Widgets.Label(inner, "RimTalkBabyNaming.Consult.Thinking".Translate() + GenText.MarchingEllipsis());
            Text.Anchor = TextAnchor.UpperLeft;
        }
        else if (_candidates.Count == 0)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(inner, (_failed ? "RimTalkBabyNaming.Failed" : "RimTalkBabyNaming.Consult.Empty").Translate());
            Text.Anchor = TextAnchor.UpperLeft;
        }
        else
        {
            DrawCandidates(inner);
        }

        // Bottom buttons
        var bottom = new Rect(inRect.x, inRect.yMax - 35f, inRect.width, 35f);
        float w = (bottom.width - 10f) / 2f;
        if (Widgets.ButtonText(new Rect(bottom.x, bottom.y, w, 35f), "RimTalkBabyNaming.Consult.Manual".Translate()))
        {
            Close();
            OpenVanillaDialog(null);
        }
        if (Widgets.ButtonText(new Rect(bottom.x + w + 10f, bottom.y, w, 35f), "Close".Translate()))
            Close();
    }

    private void DrawCandidates(Rect rect)
    {
        float textWidth = rect.width - RowButtonWidth - 16f - 10f;
        var heights = new List<float>();
        float total = 0f;
        foreach (var c in _candidates)
        {
            float h = Mathf.Max(64f, 26f + Text.CalcHeight(c.Meaning ?? "", textWidth) + 8f);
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
            Widgets.Label(nameRect, DisplayName(c).Colorize(ColoredText.NameColor));
            var meaningRect = new Rect(row.x + 4f, row.y + 26f, textWidth, row.height - 26f);
            GUI.color = new Color(0.85f, 0.85f, 0.85f);
            Widgets.Label(meaningRect, c.Meaning ?? "");
            GUI.color = Color.white;

            var pick = new Rect(row.xMax - RowButtonWidth, row.y + 4f, RowButtonWidth, 28f);
            if (Widgets.ButtonText(pick, "RimTalkBabyNaming.Consult.Pick".Translate()))
            {
                if (NamingService.Apply(_baby, c, byAuto: false)) Close();
            }
            var tweak = new Rect(pick.x, pick.yMax + 4f, RowButtonWidth, 24f);
            Text.Font = GameFont.Tiny;
            if (Widgets.ButtonText(tweak, "RimTalkBabyNaming.Consult.Tweak".Translate()))
            {
                Close();
                OpenVanillaDialog(c);
            }
            Text.Font = GameFont.Small;
            y += heights[i] + 6f;
        }
        Widgets.EndScrollView();
    }

    private static string DisplayName(BabyNameCandidate c)
    {
        return c.Nick.NullOrEmpty() || c.Nick == c.First ? c.First : "RimTalkBabyNaming.NameWithNick".Translate(c.First, c.Nick).ToString();
    }

    /// <summary>Opens the vanilla naming dialog, prefilled with a candidate when one is given.</summary>
    private void OpenVanillaDialog(BabyNameCandidate c)
    {
        if (c == null)
        {
            Find.WindowStack.Add(_baby.NamePawnDialog());
            return;
        }
        const NameFilter all = NameFilter.First | NameFilter.Nick | NameFilter.Last;
        var lastNames = new List<string>();
        foreach (var parent in new[] { _baby.GetMother(), _baby.GetFather(), _baby.GetBirthParent() })
        {
            if (parent?.Name is NameTriple t && !t.Last.NullOrEmpty() && !lastNames.Contains(t.Last)) lastNames.Add(t.Last);
        }
        var suggested = new Dictionary<NameFilter, List<string>> { { NameFilter.Last, lastNames } };
        Find.WindowStack.Add(_baby.Name is NameTriple
            ? new Dialog_NamePawn(_baby, all, all, suggested, c.First, c.Nick)
            : new Dialog_NamePawn(_baby, NameFilter.Nick, NameFilter.Nick, null, null, c.Nick));
        NamingComponent.Instance?.WatchManualNaming(_baby, _oldShort, c);
    }
}
