using System.Collections.Generic;
using System.Runtime.Serialization;
using RimTalk.Data;

namespace RimTalkAINaming;

[DataContract]
public class BabyNameCandidate
{
    [DataMember(Name = "latin")] public string Latin { get; set; }
    [DataMember(Name = "first")] public string First { get; set; }
    [DataMember(Name = "nick")] public string Nick { get; set; }
    [DataMember(Name = "last")] public string Last { get; set; }
    [DataMember(Name = "title")] public string Title { get; set; }
    [DataMember(Name = "first_latin")] public string FirstLatin { get; set; }
    [DataMember(Name = "nick_latin")] public string NickLatin { get; set; }
    [DataMember(Name = "last_latin")] public string LastLatin { get; set; }
    [DataMember(Name = "meaning")] public string Meaning { get; set; }

    public string Get(NameFieldKind kind) => kind switch
    {
        NameFieldKind.First => First,
        NameFieldKind.Nick => Nick,
        NameFieldKind.Last => Last,
        _ => Title
    };

    public string GetLatin(NameFieldKind kind) => kind switch
    {
        NameFieldKind.First => FirstLatin,
        NameFieldKind.Nick => NickLatin,
        NameFieldKind.Last => LastLatin,
        _ => null
    };

    public void Set(NameFieldKind kind, string value)
    {
        switch (kind)
        {
            case NameFieldKind.First: First = value; break;
            case NameFieldKind.Nick: Nick = value; break;
            case NameFieldKind.Last: Last = value; break;
            default: Title = value; break;
        }
    }
}

[DataContract]
public class BabyNameData : IJsonData
{
    [DataMember(Name = "names")] public List<BabyNameCandidate> Names { get; set; }

    public string GetText()
    {
        if (Names == null) return "";
        var parts = new List<string>();
        foreach (var n in Names)
        {
            if (n == null) continue;
            parts.Add($"{n.First} ({n.Nick}): {n.Meaning}");
        }
        return string.Join("\n", parts);
    }
}