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
    [DataMember(Name = "meaning")] public string Meaning { get; set; }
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
