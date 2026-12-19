using System;
using System.Collections.Generic;

namespace MagitekMonsters.Services;

public sealed class RefreshState
{
    private readonly object gate = new();
    private readonly Dictionary<string, int> known = [];
    private readonly Dictionary<string, int> knownTrainers = [];
    private readonly Dictionary<string, int> battles = [];
    private readonly Dictionary<string, int> trainers = [];
    private sealed class Receipts
    {
        private readonly HashSet<Guid> pending = [];
        private readonly HashSet<Guid> covered = [];
        private readonly Queue<Guid> recent = new();
        private bool overflow;
        public bool Requested => overflow || pending.Count > 0;
        public void Request(Guid id)
        {
            if (covered.Contains(id)) return;
            if (pending.Count >= 128) overflow = true;
            else pending.Add(id);
        }
        public void Cover(Guid id)
        {
            pending.Remove(id);
            if (!covered.Add(id)) return;
            recent.Enqueue(id);
            if (recent.Count > 128) covered.Remove(recent.Dequeue());
        }
        public void Consume() { pending.Clear(); overflow = false; }
        public void Reset() { Consume(); recent.Clear(); covered.Clear(); }
    }
    private readonly Receipts changes = new();
    private readonly Receipts trades = new();
    private bool trainer;
    private bool resyncBattle;
    private long generation;

    public long Generation { get { lock (gate) return generation; } }
    public bool IsCurrent(long value) { lock (gate) return generation == value; }
    public void Invalidate() { lock (gate) generation++; }
    public void Reset() { lock (gate) { generation++; resyncBattle = false; known.Clear(); knownTrainers.Clear(); battles.Clear(); trainers.Clear(); changes.Reset(); trades.Reset(); trainer = false; } }
    public bool HasTradeChanges { get { lock (gate) return trades.Requested; } }
    public void Trade(Guid change) { lock (gate) trades.Request(change); }
    public void CoverTradeChange(Guid change) { lock (gate) trades.Cover(change); }
    public void ConsumeTradeChanges() { lock (gate) trades.Consume(); }
    public void ResetTrades() { lock (gate) trades.Reset(); }
    public void Trainer(string? id = null, int? revision = null, string? changeId = null)
    {
        lock (gate)
        {
            if (Guid.TryParseExact(changeId, "D", out var change))
            {
                changes.Request(change);
                return;
            }
            if (id is null || revision is null) { trainer = true; return; }
            if (!knownTrainers.TryGetValue(id, out var seen) || revision > seen)
            {
                if (trainers.Count >= 64 && !trainers.ContainsKey(id)) { trainers.Clear(); trainer = true; }
                trainers[id] = Math.Max(trainers.GetValueOrDefault(id), revision.Value);
            }
        }
    }
    public void CoverTrainerChange(string changeId)
    {
        if (!Guid.TryParseExact(changeId, "D", out var change)) return;
        lock (gate) changes.Cover(change);
    }
    public void Battle(string id, int? revision)
    {
        lock (gate)
        {
            if (revision is null || !known.TryGetValue(id, out var seen) || revision > seen)
            {
                if (battles.Count >= 64 && !battles.ContainsKey(id)) { battles.Clear(); resyncBattle = trainer = true; }
                    battles[id] = Math.Max(battles.GetValueOrDefault(id), revision ?? 0);
            }
        }
    }
    public void Acknowledge(string id, int? revision, bool trainerCovered = false)
    {
        lock (gate)
        {
            if (revision is { } value)
            {
                if (!known.ContainsKey(id) && known.Count >= 64) known.Clear();
                known[id] = Math.Max(known.GetValueOrDefault(id), value);
                if (trainerCovered)
                {
                    if (!knownTrainers.ContainsKey(id) && knownTrainers.Count >= 64) knownTrainers.Clear();
                    knownTrainers[id] = Math.Max(knownTrainers.GetValueOrDefault(id), value);
                }
            }
            var seen = known.GetValueOrDefault(id);
            if (battles.TryGetValue(id, out var requested) && requested <= seen) battles.Remove(id);
            if (trainerCovered && trainers.TryGetValue(id, out requested) && requested <= knownTrainers.GetValueOrDefault(id)) trainers.Remove(id);
        }
    }
    public bool TakeTrainer()
    {
        lock (gate)
        {
            var requested = trainer || trainers.Count > 0 || changes.Requested;
            trainer = false; trainers.Clear(); changes.Consume();
            return requested;
        }
    }
    public bool HasBattle(string id) { lock (gate) return resyncBattle || battles.ContainsKey(id); }
    public bool TakeBattle(string id)
    {
        lock (gate)
        {
            var refresh = battles.Remove(id) || resyncBattle;
            resyncBattle = false;
            return refresh;
        }
    }
}
