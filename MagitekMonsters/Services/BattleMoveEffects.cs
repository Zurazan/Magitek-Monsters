using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

internal sealed class MoveEffectCatalog
{
    internal static readonly Lazy<MoveEffectCatalog> Data = new(Load);

    public Dictionary<string, int> Moves { get; init; } = new(StringComparer.Ordinal);
    public MoveEffectTrack[][] Clips { get; init; } = [];
    public Dictionary<string, MoveEffectImage> Effects { get; init; } = new(StringComparer.Ordinal);

    internal MoveEffectTrack[] Find(string move) => Moves.TryGetValue(move, out var index) ? Clips[index] : [];

    private static MoveEffectCatalog Load()
    {
        using var stream = typeof(MoveEffectCatalog).Assembly.GetManifestResourceStream("MagitekMonsters.MoveEffects.json");
        if (stream is null) return new();
        try
        {
            var catalog = JsonSerializer.Deserialize<MoveEffectCatalog>(stream, JsonSerializerOptions.Web) ?? new();
            foreach (var (name, image) in catalog.Effects) image.AtlasKey = "fx/" + name;
            return catalog;
        }
        catch (Exception error) when (error is IOException or JsonException)
        {
            Plugin.Log?.Warning(error, "Could not load battle move effects.");
            return new();
        }
    }
}

internal sealed record MoveEffectTrack(string Name, float[] From, float[] To, string Ease);
internal sealed record MoveEffectImage(float W, float H)
{
    internal string AtlasKey { get; set; } = "";
}
internal readonly record struct BattleMoveCue(int Source, int[] Targets, string Move, bool Blocked, string SourceName, string MoveName);
internal readonly record struct BattleStatCaption(int Slot, string Actor, string Text, int Direction);
internal readonly record struct BattleBallCue(int Slot, string BallId, string? RecallBallId = null, int? CaptureShakes = null, string? EffectId = null)
{
    internal const float RecallTime = .16f;
    internal const float ReleaseTime = .20f;
    internal const float CaptureThrowTime = .27f;
    internal const float ShakeTime = .14f;
    internal int Shakes => Math.Min(3, CaptureShakes ?? 0);
    internal bool Caught => CaptureShakes == 4;
    internal float OutcomeTime => CaptureThrowTime + .07f + Shakes * ShakeTime;
    internal float SendOutStart => RecallBallId is null ? 0 : RecallTime;
    internal float Duration => CaptureShakes is not null ? OutcomeTime + .25f : SendOutStart + .34f;
    internal static string Ball(string? id) => string.IsNullOrEmpty(id) ? "pokeball" : id;
}
internal readonly record struct BattleBallPlayback(bool Wild, bool Opening, BattleBallCue? Capture, string? PlayerEffect = null, string? OpponentEffect = null)
{
    internal string? Effect(int slot) => slot < 4 ? PlayerEffect : OpponentEffect;
}
internal readonly record struct BattleReaction(int Slot, string Label, string? Effect = null, bool Blocked = false, bool Transform = false,
    string? AbilityActor = null);
internal readonly record struct BattleMoveFrame(BattleMoveCue? Cue, MoveEffectTrack[] Tracks, float Milliseconds, float Progress, BattleCombatantDto?[]? Actors,
    BattleStatCaption[][]? Captions, int CaptionOffset, BattleBallCue[]? Balls, BattleCombatantDto?[]? Before, float ImpactAge,
    List<BattleReaction>? Reactions, BattleTeamCountDto? OpponentTeam = null)
{
    internal BattleHealth Health(int slot, BattleHealth hp)
    {
        if (ImpactAge is < 0 or >= .24f || Before?[slot] is not { } prior || Actors?[slot] is not { } actor ||
            prior.Ident != actor.Ident || prior.Condition == actor.Condition) return hp;
        var old = BattleBag.Health(prior.Condition);
        if (old.MaxHp == 0 && !old.Fainted || !hp.Fainted && hp.MaxHp == 0) return hp;
        var max = hp.MaxHp > 0 ? hp.MaxHp : old.MaxHp;
        var t = ImpactAge / .24f;
        var value = (int)MathF.Round(max * float.Lerp(old.Ratio, hp.Ratio, t * t * (3 - 2 * t)));
        return new(value, max, hp.Status, hp.Fainted && value == 0);
    }

    internal float FaintProgress(int slot) => Actors?[slot]?.Fainted != true ? 0 :
        Before?[slot] is { Fainted: false } ? Math.Clamp((ImpactAge - .18f) / .30f, 0, 1) : 1;

    internal bool Blocked(int slot)
    {
        if (Reactions is not null)
            foreach (var reaction in Reactions)
                if (reaction.Slot == slot && reaction.Blocked) return true;
        return false;
    }
}

internal sealed class BattleMoveEffects
{
    private const double SettleTime = .08;
    private const double CaptionTime = .9;
    internal const int CaptionsPerCard = 2;
    private const int MaxPendingSteps = 16;
    private sealed record Step(BattleMoveCue? Cue, BattleCombatantDto?[]? Before, BattleCombatantDto?[]? After,
        List<BattleStatCaption>? Stats = null, BattleBallCue[]? Balls = null, bool WildOpening = false)
    {
        public List<BattleReaction>? Reactions { get; set; }
        public int OpponentTeamDelta { get; set; }
    }
    private readonly record struct Playback(Step Step, MoveEffectTrack[] Tracks, float Length, double Start, double Duration,
        BattleStatCaption[][]? Captions, double Impact, double Tail, BattleTeamCountDto? OpponentBefore, BattleTeamCountDto? OpponentAfter)
    {
        internal double End => Start + Math.Max(Duration, Impact + Tail) + SettleTime;
    }

    private string battle = string.Empty;
    private IReadOnlyList<string>? seen;
    private BattleCombatantDto?[]? latestActors;
    private BattleTeamCountDto? latestOpponentTeam;
    private readonly Queue<Playback> playing = new();
    private readonly double[] entryPoseStarts = new double[8];
    private int revision;
    internal BattleConditions Conditions { get; } = new();

    internal void Skip()
    {
        playing.Clear();
        Array.Clear(entryPoseStarts);
    }

    internal double EntryAge(int slot, double now) =>
        entryPoseStarts[slot] > 0 ? now - entryPoseStarts[slot] : -1;

    internal bool ShowingEntryPose(int slot, double now) => EntryAge(slot, now) is >= 0 and < .26;

    internal void StartRaidEntry(double now) => Array.Fill(entryPoseStarts, now + .10);

    internal void Reset()
    {
        battle = string.Empty;
        seen = null;
        latestActors = null;
        latestOpponentTeam = null;
        Skip();
        revision = 0;
    }

    internal void Observe(string id, int nextRevision, IReadOnlyList<string> log, double now, Func<BattleCombatantDto?[]>? readActors, bool animateMoves = true,
        bool showOpeningStats = false, BattleBallPlayback? balls = null, BattleTeamCountDto? opponentTeam = null)
    {
        if (battle != id || seen is null)
        {
            battle = id;
            seen = log;
            Conditions.Read(log);
            latestActors = readActors?.Invoke();
            latestOpponentTeam = opponentTeam;
            Skip();
            revision = nextRevision;
            if (showOpeningStats && (nextRevision == 1 || balls is { Opening: true }) && IsOpening(log))
                Enqueue(Opening(log, latestActors, balls, animateMoves), now, opponentTeam);
            return;
        }
        if (nextRevision < revision || (nextRevision == revision && ReferenceEquals(seen, log))) return;
        var previous = seen;
        var before = latestActors;
        var opponentBefore = latestOpponentTeam?.Total == opponentTeam?.Total ? latestOpponentTeam : opponentTeam;
        var capture = nextRevision > revision ? balls?.Capture : null;
        latestActors = readActors?.Invoke();
        latestOpponentTeam = opponentTeam;
        seen = log;
        revision = nextRevision;
        if (log.Count == 0) { Conditions.Read(log); return; }
        if ((previous.Count == 0 && nextRevision == 1 || balls is { Opening: true } && before?.All(actor => actor is null) == true) && IsOpening(log))
        {
            Conditions.Read(log);
            Enqueue(Opening(log, latestActors, balls, animateMoves), now, opponentTeam);
            return;
        }

        var start = Math.Min(previous.Count, log.Count);
        while (start > 0)
        {
            var i = 0;
            while (i < start && previous[previous.Count - start + i] == log[i]) i++;
            if (i == start) break;
            start--;
        }
        if (start < log.Count) Conditions.Read(log, start);
        if (start == 0 || start == log.Count)
        {
            if (capture is { } ball) Enqueue([new(null, null, before ?? latestActors, Balls: [ball])], now);
            return;
        }
        Enqueue(ReadSteps(log, start, before, animateMoves, latestActors, balls, capture,
            countOpponent: opponentBefore is not null), now, opponentBefore);
    }

    private static bool IsOpening(IReadOnlyList<string> log) => log.Contains("|turn|1") &&
        !log.Any(line => line.StartsWith("|move|", StringComparison.Ordinal));

    private static List<Step> Opening(IReadOnlyList<string> log, BattleCombatantDto?[]? actors, BattleBallPlayback? playback, bool animate)
    {
        var steps = ReadSteps(log, 0, actors, animateMoves: false, intro: animate);
        if (playback is not { Opening: true } intro || actors is null) return steps;
        var opening = new List<BattleBallCue>();
        foreach (var line in log)
        {
            if (line == "|turn|1") break;
            if (!line.StartsWith("|switch|", StringComparison.Ordinal) || !TrySwitch(line.Split('|'), out var slot)
                || intro.Wild && slot >= 4 || opening.Any(ball => ball.Slot == slot)) continue;
            if (actors[slot] is { Fainted: false } actor)
                opening.Add(new(slot, BattleBallCue.Ball(actor.Pokeball), EffectId: playback?.Effect(slot)));
        }
        if (opening.Count > 0) steps.Insert(0, new(null, null, actors, Balls: opening.ToArray(), WildOpening: intro.Wild));
        return steps;
    }

    private void Enqueue(List<Step> steps, double now, BattleTeamCountDto? opponentTeam = null)
    {
        Advance(now);
        var nextStart = playing.Count == 0 ? now : playing.Last().End;
        var first = Math.Max(0, steps.Count - MaxPendingSteps);
        for (var index = 0; index < steps.Count; index++)
        {
            if (playing.Count >= MaxPendingSteps) break;
            var step = steps[index];
            var opponentBefore = opponentTeam;
            if (opponentTeam is { Total: > 0 } team && step.OpponentTeamDelta != 0)
                opponentTeam = team with { Remaining = Math.Clamp(team.Remaining + step.OpponentTeamDelta, 0, team.Total) };
            if (index < first) continue;
            var tracks = step.Cue is { Blocked: false } cue ? MoveEffectCatalog.Data.Value.Find(cue.Move) : [];
            var length = tracks.Length == 0 ? 220 : Math.Max(1, tracks.Max(track => track.To[0]));
            var duration = Math.Clamp(length * .00085, .30, 3);
            if (step.Balls is { Length: > 0 } balls) duration = balls.Max(ball => ball.Duration);
            BattleStatCaption[][]? captions = null;
            if (step.Stats is { Count: > 0 } stats)
            {
                captions = new BattleStatCaption[8][];
                foreach (var group in stats.GroupBy(stat => stat.Slot)) captions[group.Key] = group.ToArray();
                duration = Math.Ceiling(captions.Max(card => card?.Length ?? 0) / (double)CaptionsPerCard) * CaptionTime;
            }
            var contact = tracks.FirstOrDefault(track => track.Name == "@target")?.From[0] ?? length * .63f;
            var impact = step.Cue is null ? 0 : duration * Math.Clamp(contact / length, .25f, .85f);
            var tail = 0d;
            if (step.Before is { } before && step.After is { } after && step.Balls is null)
                for (var slot = 0; slot < after.Length; slot++)
                    if (before[slot] is { Fainted: false } prior && after[slot] is { } actor && actor.Condition != prior.Condition)
                        tail = Math.Max(tail, actor.Fainted ? .48 : .24);
            if (step.Reactions is { Count: > 0 } reactions)
            {
                if (reactions.Exists(r => r.Transform)) { duration = .62; impact = .29; }
                else tail = Math.Max(tail, .50);
                if (reactions.Exists(r => r.AbilityActor is not null)) tail = Math.Max(tail, .78);
            }
            var clip = new Playback(step, tracks, length, nextStart, duration, captions, impact, tail, opponentBefore, opponentTeam);
            playing.Enqueue(clip);
            nextStart = clip.End;
        }
    }

    private void Advance(double now)
    {
        while (playing.TryPeek(out var clip) && now >= clip.End) playing.Dequeue();
    }

    internal BattleMoveFrame? Frame(double now)
    {
        Advance(now);
        if (!playing.TryPeek(out var clip) || now < clip.Start) return null;
        // Let the pose finish during the next prompt without holding up input.
        if (clip.Step.WildOpening) entryPoseStarts[4] = clip.Start + .10;
        if (clip.Step.Balls is { } balls)
            foreach (var ball in balls)
                if (ball.CaptureShakes is null)
                    entryPoseStarts[ball.Slot] = clip.Start + ball.SendOutStart + BattleBallCue.ReleaseTime + .08;
        var progress = (float)Math.Min(1, (now - clip.Start) / clip.Duration);
        var milliseconds = clip.Length * progress;
        var age = (float)(now - clip.Start - clip.Impact);
        var actors = age < 0 ? clip.Step.Before : clip.Step.After;
        if (clip.Step.Balls is [{ RecallBallId: not null }] && progress * clip.Duration < BattleBallCue.RecallTime) actors = clip.Step.Before;
        var offset = (int)Math.Floor(Math.Min(now - clip.Start, clip.Duration - .001) / CaptionTime) * CaptionsPerCard;
        return new(clip.Step.Cue, clip.Tracks, milliseconds, progress, actors, clip.Captions, offset, clip.Step.Balls,
            clip.Step.Balls is null ? clip.Step.Before : null, age, clip.Step.Reactions, age < 0 ? clip.OpponentBefore : clip.OpponentAfter);
    }

    private static List<Step> ReadSteps(IReadOnlyList<string> log, int start, BattleCombatantDto?[]? before, bool animateMoves,
        BattleCombatantDto?[]? latest = null, BattleBallPlayback? playback = null, BattleBallCue? capture = null, bool intro = false, bool countOpponent = false)
    {
        var steps = new List<Step>();
        var actors = before is null ? null : (BattleCombatantDto?[])before.Clone();
        Step? active = null;
        List<BattleStatCaption>? captions = null;
        var activeIndex = -1;
        var formSlot = -1;
        BattleCombatantDto? previousForm = null;
        BattleCombatantDto?[]? Snapshot() => (BattleCombatantDto?[]?)actors?.Clone();
        void StartStep(BattleMoveCue? move = null)
        {
            active = new(move, Snapshot(), Snapshot());
            activeIndex = steps.Count;
            steps.Add(active);
            captions = null;
        }
        void AddAbility(string[] parts)
        {
            if (ReadAbility(parts) is not { } ability) return;
            if (active is null) StartStep();
            var reactions = active!.Reactions ??= [];
            if (!reactions.Contains(ability)) reactions.Add(ability);
        }
        var captureIndex = start;
        if (capture is not null)
            for (var i = log.Count - 1; i >= start; i--)
                if (log[i].StartsWith("|message|Trainer threw a ", StringComparison.Ordinal)) { captureIndex = i; break; }
        for (var i = start; i < log.Count; i++)
        {
            var line = log[i];
            if (i == captureIndex && capture is { } thrown)
            {
                steps.Add(new(null, null, actors is null ? latest : (BattleCombatantDto?[])actors.Clone(), Balls: [thrown]));
                active = null; captions = null;
            }
            if (line.StartsWith("|move|", StringComparison.Ordinal))
            {
                active = null; captions = null;
                if (!animateMoves) continue;
                var parts = line.Split('|');
                if (parts.Length < 5 || Slot(parts[2]) is not int source) continue;
                var target = Slot(parts[4]) ?? source;
                var spread = parts.Skip(5).FirstOrDefault(part => part.StartsWith("[spread] ", StringComparison.Ordinal));
                var targets = spread is null ? [target] : spread[9..].Split(',').Select(value => Slot(value.Trim()))
                    .OfType<int>().Distinct().ToArray();
                var cue = new BattleMoveCue(source, targets.Length == 0 ? [target] : targets, SpriteNames.Normalize(parts[3]).ToLowerInvariant(), false, Name(parts[2]), parts[3]);
                StartStep(cue);
            }
            else if (line.StartsWith("|-", StringComparison.Ordinal)
                && (line.Contains("boost|", StringComparison.Ordinal) || line == "|-clearallboost"))
            {
                var parts = line.Split('|');
                AddAbility(parts);
                var changes = captions ?? [];
                ReadStatCaptions(parts, actors, changes);
                if (captions is null && changes.Count > 0)
                {
                    captions = changes;
                    var field = animateMoves ? active?.After ?? (actors is null ? null : (BattleCombatantDto?[])actors.Clone()) : null;
                    steps.Add(new(null, null, field, changes));
                }
            }
            else if (line.StartsWith('|'))
            {
                var parts = line.Split('|');
                if (animateMoves || intro)
                {
                    if (parts.Length >= 3 && Slot(parts[2]) is int subject)
                    {
                        if (parts[1] is "detailschange" or "-formechange")
                        {
                            formSlot = subject;
                            previousForm = actors?[subject];
                        }
                        var reaction = Reaction(parts, subject);
                        var hp = parts[1] is "-damage" or "-heal" or "-sethp";
                        var standalone = reaction.HasValue && parts[1] == "cant" || parts[1] == "-activate" && parts.ElementAtOrDefault(3) == "confusion"
                            || hp && parts.Any(p => p is "[from] psn" or "[from] brn" or "[from] Leech Seed" or "[from] item: Leftovers"
                                or "[from] Sandstorm" or "[from] Hail" or "[from] Grassy Terrain" or "[from] den revival");
                        if (reaction is { Transform: true } || standalone && animateMoves ||
                            active is null && animateMoves && (reaction.HasValue || hp))
                            StartStep();
                        if (active is not null && reaction is { } effect)
                        {
                            if (effect.Transform && formSlot == subject && previousForm is not null && active.Before is { } prior)
                                prior[subject] = previousForm;
                            var reactions = active.Reactions ??= [];
                            if (!reactions.Contains(effect)) reactions.Add(effect);
                            if (effect.Blocked && active.Cue is { Targets.Length: 1 } cue)
                                steps[activeIndex] = active = active with { Cue = cue with { Blocked = true } };
                        }
                        if (parts[1] is not ("detailschange" or "-formechange")) formSlot = -1;
                    }
                }
                AddAbility(parts);
                if (countOpponent && parts.Length >= 3 && parts[2].StartsWith("p2", StringComparison.Ordinal))
                {
                    var delta = parts[1] == "faint" ? -1
                        : IsRevivalBlessingHeal(parts) ? 1 : 0;
                    if (delta != 0 && (active is not null || animateMoves))
                    {
                        if (active is null) StartStep();
                        active!.OpponentTeamDelta += delta;
                    }
                }
                if (actors is not null && playback is { } presentation && TrySwitch(parts, out var slot) && (!presentation.Wild || slot < 4))
                {
                    var outgoing = actors[slot];
                    var prior = (BattleCombatantDto?[])actors.Clone();
                    ApplyFieldLine(parts, actors, active?.After, latest);
                    if (actors[slot] is { Fainted: false } incoming && !ReferenceEquals(outgoing, incoming))
                    {
                        var recall = outgoing is { Fainted: false } ? BattleBallCue.Ball(outgoing.Pokeball) : null;
                        steps.Add(new(null, prior, (BattleCombatantDto?[])actors.Clone(),
                            Balls: [new(slot, BattleBallCue.Ball(incoming.Pokeball), recall, EffectId: playback?.Effect(slot))]));
                    }
                }
                else if (actors is not null) ApplyFieldLine(parts, actors, active?.After, latest);
                if (line == "|upkeep" || line.StartsWith("|turn|", StringComparison.Ordinal) || line.StartsWith("|switch|", StringComparison.Ordinal)
                    || line.StartsWith("|drag|", StringComparison.Ordinal) || line.StartsWith("|swap|", StringComparison.Ordinal))
                { active = null; captions = null; }
            }
        }
        return steps;
    }

    private static BattleReaction? Reaction(string[] parts, int slot)
    {
        var value = parts.ElementAtOrDefault(3) ?? "";
        var cause = parts.FirstOrDefault(p => p.StartsWith("[from] ", StringComparison.Ordinal));
        if (parts[1] is "-damage" && cause is "[from] psn" or "[from] brn")
            return cause == "[from] psn" ? new(slot, "Poison", "psn") : new(slot, "Burn", "brn");
        if (parts[1] is "cant" or "-status")
            return value switch
            {
                "brn" => new(slot, "Burned!", "brn"),
                "psn" or "tox" => new(slot, value == "tox" ? "Badly poisoned!" : "Poisoned!", "psn"),
                "slp" => new(slot, "Asleep", "slp"),
                "par" => new(slot, "Paralyzed!", "par"),
                "frz" => new(slot, "Frozen!", "frz"),
                _ => null
            };
        return parts[1] switch
        {
            "-supereffective" => new(slot, "Super effective!"),
            "-resisted" => new(slot, "Not very effective"),
            "-crit" => new(slot, "Critical hit!"),
            "-miss" => new(Slot(value) ?? slot, "Missed!", Blocked: true),
            "-immune" => new(slot, "No effect!", Blocked: true),
            "-fail" => new(slot, "Failed!", Blocked: true),
            "-activate" when value == "move: Psychic Terrain" => new(slot, "Blocked by Psychic Terrain", Blocked: true),
            "-block" or "-activate" when value is "move: Protect" or "move: Detect" or "move: Wide Guard" or "move: Quick Guard"
                or "move: King's Shield" or "move: Spiky Shield" or "move: Baneful Bunker" or "move: Obstruct" or "move: Silk Trap"
                or "move: Burning Bulwark" or "move: Max Guard" => new(slot, "Protected!", Blocked: true),
            "-activate" or "-start" when value == "confusion" => new(slot, "Confused!", "confusion"),
            "-mega" => new(slot, "Mega Evolution", "mega", Transform: true),
            "-primal" => new(slot, "Primal Reversion", value == "Blue Orb" ? "alpha" : "omega", Transform: true),
            "-terastallize" => new(slot, "Terastallized!", "tera", Transform: true),
            "-start" when value == "Dynamax" => new(slot, parts.Contains("Gmax") ? "Gigantamax!" : "Dynamax!", "max", Transform: true),
            _ => null
        };
    }

    private static BattleReaction? ReadAbility(string[] parts)
    {
        if (parts.Length < 4 || !parts[1].StartsWith('-') || parts.Contains("[silent]", StringComparer.Ordinal)) return null;
        const string prefix = "ability: ";
        const string from = "[from] " + prefix;
        var command = parts[1];
        var source = parts[2];
        var value = parts[3];
        var cause = Array.Find(parts, part => part.StartsWith(from, StringComparison.Ordinal));
        string ability;
        if (command == "-ability") ability = cause is null ? value : cause[from.Length..];
        else if (command is "-activate" or "-block" && value.StartsWith(prefix, StringComparison.Ordinal))
            ability = value[prefix.Length..];
        else if (cause is not null)
        {
            var owner = Array.Find(parts, part => part.StartsWith("[of] ", StringComparison.Ordinal));
            if (owner is not null) source = owner[5..];
            else if (command is not ("-heal" or "-immune")) return null;
            ability = cause[from.Length..];
        }
        else return null;
        return ability.Length > 0 && Slot(source) is int slot && source.Contains(':')
            ? new(slot, ability, AbilityActor: Name(source)) : null;
    }

    private static void ReadStatCaptions(string[] parts, BattleCombatantDto?[]? actors, List<BattleStatCaption> captions)
    {
        if (parts[1] == "-clearallboost")
        {
            if (actors is not null)
                for (var slot = 0; slot < actors.Length; slot++)
                    if (actors[slot] is { Fainted: false } actor) captions.Add(new(slot, actor.Name, "Stats reset", 0));
            return;
        }
        if (parts.Length < 3 || Slot(parts[2]) is not int target) return;
        var name = Name(parts[2]);
        if (parts[1] is "-boost" or "-unboost" or "-setboost")
        {
            if (parts.Length < 5 || !int.TryParse(parts[4], out var stage) || stage is < -6 or > 6) return;
            var stat = parts[3] switch
            {
                "atk" => "Atk", "def" => "Def", "spa" => "Sp. Atk", "spd" => "Sp. Def",
                "spe" => "Speed", "accuracy" => "Accuracy", "evasion" => "Evasion", _ => null
            };
            if (stat is null || parts[1] != "-setboost" && stage <= 0) return;
            if (parts[1] == "-unboost") stage = -stage;
            var change = stage > 0 ? $"+{stage}" : stage.ToString(System.Globalization.CultureInfo.InvariantCulture);
            captions.Add(new(target, name, $"{stat}{(parts[1] == "-setboost" ? " =" : "")} {change}", Math.Sign(stage)));
            return;
        }
        var (label, direction) = parts[1] switch
        {
            "-clearboost" => ("Stats reset", 0),
            "-clearpositiveboost" => ("Boosts lost", -1),
            "-clearnegativeboost" => ("Drops cleared", 1),
            "-invertboost" => ("Stats inverted", 0),
            "-swapboost" => ("Stats swapped", 0),
            "-copyboost" => ("Stats copied", 0),
            _ => (null, 0)
        };
        if (label is null) return;
        captions.Add(new(target, name, label, direction));
        if (parts[1] == "-swapboost" && parts.Length > 3 && Slot(parts[3]) is int other)
            captions.Add(new(other, Name(parts[3]), label, direction));
    }

    private static string Name(string ident) => ident[(ident.IndexOf(':') + 1)..].Trim();

    private static bool TrySwitch(string[] parts, out int slot)
    {
        slot = 0;
        if (parts.Length < 5 || parts[1] != "switch" || Slot(parts[2]) is not int actor || parts.Contains("[still]", StringComparer.Ordinal)) return false;
        slot = actor;
        return true;
    }

    private static void ApplyFieldLine(string[] parts, BattleCombatantDto?[] actors, BattleCombatantDto?[]? impact, BattleCombatantDto?[]? latest = null)
    {
        if (parts.Length < 3 || Slot(parts[2]) is not int slot) return;
        var name = Name(parts[2]);
        var value = parts.ElementAtOrDefault(3) ?? "";
        var actor = actors[slot];
        if (parts[1] == "swap" && int.TryParse(value, out var position) && position is >= 0 and < 4)
        {
            var other = slot / 4 * 4 + position;
            (actors[slot], actors[other]) = (actors[other], actors[slot]);
            return;
        }
        var reveal = parts[1] == "replace";
        if (reveal && parts.Length >= 4 || parts[1] is "switch" or "drag" && parts.Length >= 5)
        {
            var details = value.Split(',', StringSplitOptions.TrimEntries);
            var level = 100;
            foreach (var part in details)
                if (part.StartsWith('L') && int.TryParse(part.AsSpan(1), out var parsed)) { level = parsed; break; }
            var health = parts.ElementAtOrDefault(4);
            if (reveal && string.IsNullOrEmpty(health)) health = actor?.Condition;
            var fainted = health?.EndsWith(" fnt", StringComparison.Ordinal) == true;
            var incoming = new BattleCombatantDto
            {
                Ident = parts[2], Name = name, Species = details[0], Shiny = details.Contains("shiny"), Active = !fainted, Fainted = fainted,
                Level = level, Gender = VisibleGender(details), Condition = health ?? "", TeraType = reveal ? actor?.TeraType ?? "" : "",
                Types = reveal ? actor?.Types : null, StatStages = reveal ? actor?.StatStages : null,
                Pokeball = latest?[slot] is { } final && final.Name == name && final.Species == details[0] ? final.Pokeball : null,
            };
            actors[slot] = incoming;
            if (reveal && actor is not null && impact?[slot]?.Ident == actor.Ident) impact[slot] = incoming;
            return;
        }
        // A disguise can give an active slot a different name in the log.
        if (actor is null || parts[2].IndexOf(':') != 3 && (actor.Name != name || IsRevivalBlessingHeal(parts))) return;
        if (parts[1] == "-transform" && Slot(value) is int target && actors[target] is { } copied)
        {
            var transformed = CopyActor(actor, actor.Condition, copied.Species, actor.TeraType);
            transformed.Types = copied.Types;
            actors[slot] = transformed;
            if (impact?[slot]?.Ident == actor.Ident) impact[slot] = transformed;
            return;
        }
        if (parts[1] == "-start" && value is "typechange" or "typeadd" && parts.Length > 4)
        {
            var changedType = CopyActor(actor, actor.Condition, actor.Species, actor.TeraType);
            var types = parts[4].Split('/', StringSplitOptions.RemoveEmptyEntries);
            changedType.Types = value == "typechange" ? types
                : (actor.Types ?? SpeciesDisplayCatalog.Get(actor.Species)?.Types ?? []).Union(types).ToArray();
            actors[slot] = changedType;
            if (impact?[slot]?.Ident == actor.Ident) impact[slot] = changedType;
            return;
        }
        if (parts[1] is "detailschange" or "-formechange" or "-terastallize")
        {
            var tera = parts[1] == "-terastallize";
            var details = tera ? [] : value.Split(',', StringSplitOptions.TrimEntries);
            var changedForm = CopyActor(actor, actor.Condition, tera ? actor.Species : details[0], tera ? value : actor.TeraType);
            if (parts[1] == "detailschange") changedForm.Gender = VisibleGender(details);
            actors[slot] = changedForm;
            if (impact?[slot]?.Ident == actor.Ident && parts[1] != "detailschange") impact[slot] = changedForm;
            return;
        }
        var condition = parts[1] switch
        {
            "-damage" or "-heal" or "-sethp" when value.Length > 0 => value,
            "faint" => "0 fnt",
            "-status" when value.Length > 0 => actor.Condition.Split(' ')[0] + " " + value,
            "-curestatus" => actor.Condition.Split(' ')[0],
            _ => null,
        };
        if (condition is null) return;
        var changed = CopyActor(actor, condition, actor.Species, actor.TeraType);
        actors[slot] = changed;
        if (impact?[slot] is { } previous && previous.Ident == actor.Ident)
            impact[slot] = CopyActor(previous, condition, previous.Species, previous.TeraType);
        if (parts[1] == "-sethp" && parts.Length > 5 && Slot(parts[4]) is not null)
            ApplyFieldLine(["", "-sethp", parts[4], parts[5]], actors, impact);
    }

    private static bool IsRevivalBlessingHeal(string[] parts) =>
        parts[1] == "-heal" && parts.Contains("[from] move: Revival Blessing");

    private static BattleCombatantDto CopyActor(BattleCombatantDto actor, string condition, string species, string teraType) => new()
    {
        Ident = actor.Ident, Name = actor.Name, Species = species, Level = actor.Level, Gender = actor.Gender, Shiny = actor.Shiny, TeraType = teraType,
        Condition = condition, Fainted = condition.EndsWith(" fnt", StringComparison.Ordinal), Active = actor.Active, StatStages = actor.StatStages,
        Types = species == actor.Species ? actor.Types : null, Pokeball = actor.Pokeball,
    };

    private static string VisibleGender(string[] details) => Array.Find(details, part => part is "M" or "F") ?? "";

    private static int? Slot(string value)
    {
        if (value.Length < 2 || value[0] != 'p' || value[1] is not ('1' or '2') || value.Length > 2 && value[2] is not (>= 'a' and <= 'd' or ':')) return null;
        var slot = value.Length >= 3 && value[2] != ':' ? value[2] - 'a' : 0;
        return (value[1] - '1') * 4 + slot;
    }
}
