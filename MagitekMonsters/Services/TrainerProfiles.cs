using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public sealed class TrainerProfiles
{
    private readonly object gate = new();
    private readonly Dictionary<string, Task<TrainerProfileDto>> cards = new(StringComparer.OrdinalIgnoreCase);

    public Task<TrainerProfileDto> Get(string id, Func<Task<TrainerProfileDto>> fetch)
    {
        id = id.Trim();
        TaskCompletionSource<TrainerProfileDto> completion;
        lock (gate)
        {
            if (cards.TryGetValue(id, out var pending)) return pending;
            completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            cards[id] = completion.Task;
        }
        _ = Fetch();
        return completion.Task;

        async Task Fetch()
        {
            try
            {
                var card = await fetch().ConfigureAwait(false);
                Remove();
                completion.TrySetResult(card);
            }
            catch (Exception exception)
            {
                Remove();
                completion.TrySetException(exception);
            }
        }

        void Remove()
        {
            lock (gate)
                if (cards.TryGetValue(id, out var pending) && pending == completion.Task) cards.Remove(id);
        }
    }

    public void Clear() { lock (gate) cards.Clear(); }
}
