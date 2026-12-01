using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RimWorld;
using Verse;

namespace RimTalkBabyNaming;

/// <summary>
/// Runs "leave it to the AI" naming. AI tasks finish on a worker thread; results are only read here, on the main thread.
/// Nothing is saved: an unfinished request is simply dropped on load and vanilla naming stays available.
/// </summary>
public class NamingComponent : GameComponent
{
    public static NamingComponent Instance => Current.Game?.GetComponent<NamingComponent>();

    private class Job
    {
        public Pawn Baby;
        public Task<BabyNameData> Task;
    }

    private readonly List<Job> _jobs = new();
    private readonly Queue<Pawn> _waiting = new();

    private class Watch
    {
        public Pawn Baby;
        public string OldShort;
        public BabyNameCandidate Candidate;
    }

    // Candidates the player opened in the vanilla dialog to tweak. Memories are written once vanilla accepts a name.
    private readonly List<Watch> _watches = new();

    public void WatchManualNaming(Pawn baby, string oldShort, BabyNameCandidate candidate)
    {
        _watches.RemoveAll(w => w.Baby == baby);
        _watches.Add(new Watch { Baby = baby, OldShort = oldShort, Candidate = candidate });
    }

    public NamingComponent(Game game) { }

    public bool IsAutoNaming(Pawn pawn) => _jobs.Any(j => j.Baby == pawn) || _waiting.Contains(pawn);

    public void StartAutoNaming(Pawn pawn)
    {
        if (pawn == null || IsAutoNaming(pawn)) return;
        _waiting.Enqueue(pawn);
        Messages.Message("RimTalkBabyNaming.AutoStarted".Translate(NamingService.FullName(pawn)), pawn, MessageTypeDefOf.SilentInput, historical: false);
    }

    public override void GameComponentUpdate()
    {
        for (int i = _watches.Count - 1; i >= 0; i--)
        {
            var w = _watches[i];
            if (w.Baby == null || w.Baby.Destroyed) { _watches.RemoveAt(i); continue; }
            if (w.Baby.babyNamingDeadline == -1)
            {
                _watches.RemoveAt(i);
                // Keep the meaning only if the player kept the AI's first name.
                bool kept = w.Baby.Name is NameTriple t ? t.First == w.Candidate.First : w.Baby.Name?.ToStringShort == w.Candidate.Nick;
                NamingService.OnNamed(w.Baby, w.OldShort, kept ? w.Candidate.Meaning : null);
            }
            else if (w.Baby.babyNamingDeadline < Find.TickManager.TicksGame)
            {
                _watches.RemoveAt(i);
            }
        }

        // One request at a time, so we do not crowd RimTalk's dialogue.
        if (_jobs.Count == 0 && _waiting.Count > 0)
        {
            var baby = _waiting.Dequeue();
            if (NamingService.CanName(baby))
                _jobs.Add(new Job { Baby = baby, Task = NamingService.RequestNames(baby, 1, null, null) });
        }

        for (int i = _jobs.Count - 1; i >= 0; i--)
        {
            var job = _jobs[i];
            if (!job.Task.IsCompleted) continue;
            _jobs.RemoveAt(i);

            BabyNameData data = job.Task.Status == TaskStatus.RanToCompletion ? job.Task.Result : null;
            if (!NamingService.CanName(job.Baby)) continue; // named by hand meanwhile, died, or deadline passed
            var candidate = NamingService.Clean(data).FirstOrDefault();
            if (candidate == null)
            {
                Messages.Message("RimTalkBabyNaming.Failed".Translate(), job.Baby, MessageTypeDefOf.RejectInput, historical: false);
                continue;
            }
            NamingService.Apply(job.Baby, candidate, byAuto: true);
        }
    }
}
