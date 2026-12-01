using HarmonyLib;
using UnityEngine;
using Verse;

namespace RimTalkBabyNaming;

public enum NamingMode
{
    AskEachTime,
    AutoDelegate
}

public class BabyNamingSettings : ModSettings
{
    public NamingMode Mode = NamingMode.AskEachTime;
    public int CandidateCount = 5;
    public string NamingStyle = "";
    public bool RecordMemory = true;
    public bool UpdateOldMemories = true;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref Mode, "mode", NamingMode.AskEachTime);
        Scribe_Values.Look(ref CandidateCount, "candidateCount", 5);
        Scribe_Values.Look(ref NamingStyle, "namingStyle", "");
        Scribe_Values.Look(ref RecordMemory, "recordMemory", true);
        Scribe_Values.Look(ref UpdateOldMemories, "updateOldMemories", true);
    }
}

public class BabyNamingMod : Mod
{
    public static BabyNamingSettings Settings;

    public BabyNamingMod(ModContentPack content) : base(content)
    {
        Settings = GetSettings<BabyNamingSettings>();
        new Harmony("KLR.RimTalkBabyNaming").PatchAll(typeof(BabyNamingMod).Assembly);
    }

    public override string SettingsCategory() => "RimTalkBabyNaming.SettingsCategory".Translate();

    public override void DoSettingsWindowContents(Rect inRect)
    {
        var s = Settings;
        var list = new Listing_Standard();
        list.Begin(inRect);

        list.Label("RimTalkBabyNaming.Settings.Mode".Translate());
        if (list.RadioButton("RimTalkBabyNaming.Settings.Mode.AskEachTime".Translate(), s.Mode == NamingMode.AskEachTime))
            s.Mode = NamingMode.AskEachTime;
        if (list.RadioButton("RimTalkBabyNaming.Settings.Mode.AutoDelegate".Translate(), s.Mode == NamingMode.AutoDelegate))
            s.Mode = NamingMode.AutoDelegate;
        TinyLabel(list, "RimTalkBabyNaming.Settings.Mode.Desc".Translate());
        list.Gap();

        list.Label("RimTalkBabyNaming.Settings.CandidateCount".Translate(s.CandidateCount));
        s.CandidateCount = Mathf.RoundToInt(list.Slider(s.CandidateCount, 1, 8));
        list.Gap();

        list.Label("RimTalkBabyNaming.Settings.NamingStyle".Translate());
        TinyLabel(list, "RimTalkBabyNaming.Settings.NamingStyle.Desc".Translate());
        s.NamingStyle = list.TextEntry(s.NamingStyle ?? "", 3);
        list.Gap();

        list.CheckboxLabeled("RimTalkBabyNaming.Settings.RecordMemory".Translate(), ref s.RecordMemory,
            "RimTalkBabyNaming.Settings.RecordMemory.Desc".Translate());
        list.CheckboxLabeled("RimTalkBabyNaming.Settings.UpdateOldMemories".Translate(), ref s.UpdateOldMemories,
            "RimTalkBabyNaming.Settings.UpdateOldMemories.Desc".Translate());

        list.End();
    }

    private static void TinyLabel(Listing_Standard list, string text)
    {
        var old = Text.Font;
        Text.Font = GameFont.Tiny;
        GUI.color = Color.gray;
        list.Label(text);
        GUI.color = Color.white;
        Text.Font = old;
    }
}
